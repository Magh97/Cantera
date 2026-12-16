using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Candidates;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// G3. Deactivating an account and erasing a candidate are requested by one administrator and
/// executed only by a different one; the requester cannot decide its own request, and a rejection
/// leaves the target untouched.
/// </summary>
public sealed class AdminApprovalTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public AdminApprovalTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_requester_cannot_approve_and_a_second_administrator_deactivates_the_user()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var targetEmail = $"target-{suffix}@login.test";
        var approverEmail = $"approver-{suffix}@login.test";
        var target = await _fixture.CreateUserAsync(targetEmail, Password, RoleKeys.Recruiter);
        await _fixture.CreateUserAsync(approverEmail, Password, RoleKeys.Administrator);

        using var factory = new CanteraApiFactory(_fixture);
        using var requester = await ClientAsync(factory, PostgresFixture.LoginEmail, PostgresFixture.LoginPassword);
        using var approver = await ClientAsync(factory, approverEmail, Password);

        var requested = await requester.PatchAsJsonAsync(
            $"/api/v1/users/{target.Id}",
            new { active = false, reason = "Offboarding" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var approval = await requested.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);
        Assert.NotNull(approval);
        Assert.Equal("user.deactivate", approval.Action);
        Assert.Equal("pending", approval.Status);
        Assert.Equal(targetEmail, approval.TargetLabel);
        Assert.Equal("Offboarding", approval.Reason);

        // A second request for the same action and target is the same pending approval.
        var duplicate = await requester.PatchAsJsonAsync(
            $"/api/v1/users/{target.Id}",
            new { active = false, reason = "Again" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Accepted, duplicate.StatusCode);
        var duplicateApproval = await duplicate.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);
        Assert.Equal(approval.Id, duplicateApproval!.Id);

        // The same administrator cannot be the second signature.
        var self = await requester.PostAsJsonAsync(
            $"/api/v1/admin-approvals/{approval.Id}/approve", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
        var selfBody = await self.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("SECOND_ADMINISTRATOR_REQUIRED", selfBody!.Code);

        var pending = await approver.GetFromJsonAsync<List<ApprovalBody>>(
            "/api/v1/admin-approvals", CancellationToken.None);
        Assert.Contains(pending!, row => row.Id == approval.Id);

        var approved = await approver.PostAsJsonAsync(
            $"/api/v1/admin-approvals/{approval.Id}/approve", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var decided = await approved.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);
        Assert.Equal("approved", decided!.Status);
        Assert.Equal(approverEmail, decided.DecidedByEmail);

        using var login = factory.CreateClient();
        var attempt = await login.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = targetEmail, password = Password },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);

        var noLongerPending = await approver.GetFromJsonAsync<List<ApprovalBody>>(
            "/api/v1/admin-approvals", CancellationToken.None);
        Assert.DoesNotContain(noLongerPending!, row => row.Id == approval.Id);
    }

    [Fact]
    public async Task A_second_administrator_rejects_and_the_target_stays_untouched()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var targetEmail = $"reject-{suffix}@login.test";
        var approverEmail = $"reject-approver-{suffix}@login.test";
        var target = await _fixture.CreateUserAsync(targetEmail, Password, RoleKeys.Recruiter);
        await _fixture.CreateUserAsync(approverEmail, Password, RoleKeys.Administrator);

        using var factory = new CanteraApiFactory(_fixture);
        using var requester = await ClientAsync(factory, PostgresFixture.LoginEmail, PostgresFixture.LoginPassword);
        using var approver = await ClientAsync(factory, approverEmail, Password);

        var requested = await requester.PatchAsJsonAsync(
            $"/api/v1/users/{target.Id}",
            new { active = false, reason = "Review" },
            CancellationToken.None);
        var approval = await requested.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);

        var rejected = await approver.PostAsJsonAsync(
            $"/api/v1/admin-approvals/{approval!.Id}/reject",
            new { reason = "Keep the account" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var decided = await rejected.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);
        Assert.Equal("rejected", decided!.Status);
        Assert.Equal("Keep the account", decided.DecisionReason);

        using var login = factory.CreateClient();
        var attempt = await login.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = targetEmail, password = Password },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, attempt.StatusCode);
    }

    [Fact]
    public async Task A_candidate_erasure_is_executed_only_after_the_second_administrator_approves()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var approverEmail = $"erase-approver-{suffix}@login.test";
        await _fixture.CreateUserAsync(approverEmail, Password, RoleKeys.Administrator);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Persona Borrar {suffix}", $"erase-approval-{suffix}@example.test", phone: null);

        await using (var db = _fixture.CreateContext())
        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id))
        {
            db.Candidates.Add(candidate);
            await db.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }

        using var factory = new CanteraApiFactory(_fixture);
        using var requester = await ClientAsync(factory, PostgresFixture.LoginEmail, PostgresFixture.LoginPassword);
        using var approver = await ClientAsync(factory, approverEmail, Password);

        var requested = await requester.PostAsync(
            $"/api/v1/candidates/{candidate.Id}/erase?reason=Retention",
            content: null,
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var approval = await requested.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);
        Assert.Equal("candidate.erase", approval!.Action);
        Assert.Equal("pending", approval.Status);

        await using (var db = _fixture.CreateContext())
        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id))
        {
            var row = await db.Candidates.AsNoTracking().SingleAsync(row => row.Id == candidate.Id);
            Assert.Null(row.AnonymizedAt);
            await transaction.CommitAsync(CancellationToken.None);
        }

        var approved = await approver.PostAsJsonAsync(
            $"/api/v1/admin-approvals/{approval.Id}/approve", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var decided = await approved.Content.ReadFromJsonAsync<ApprovalBody>(CancellationToken.None);
        Assert.Equal("approved", decided!.Status);

        await using (var db = _fixture.CreateContext())
        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id))
        {
            var row = await db.Candidates.AsNoTracking().SingleAsync(row => row.Id == candidate.Id);
            Assert.NotNull(row.AnonymizedAt);
            await transaction.CommitAsync(CancellationToken.None);
        }
    }

    private static async Task<HttpClient> ClientAsync(
        CanteraApiFactory factory, string email, string password)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record ApprovalBody(
        Guid Id,
        string Action,
        Guid TargetId,
        string TargetLabel,
        string? Reason,
        Guid RequestedBy,
        string? RequestedByEmail,
        DateTimeOffset RequestedAt,
        string Status,
        Guid? DecidedBy,
        string? DecidedByEmail,
        DateTimeOffset? DecidedAt,
        string? DecisionReason);

    private sealed record ErrorBody(string Code);
}
