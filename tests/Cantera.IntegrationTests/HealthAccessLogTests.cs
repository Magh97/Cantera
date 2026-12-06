using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-035. Every read of a health record leaves one row with the actor, the candidate, the purpose
/// and the instant; the log reads back newest first. A recruiter and a portal token cannot read the
/// log, and the log has no update or delete.
/// </summary>
public sealed class HealthAccessLogTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthAccessLogTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Each_health_read_leaves_one_row_with_actor_candidate_and_purpose()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, candidateName) = await CandidateAsync();
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var first = await admin.GetAsync(
            $"/api/v1/candidates/{candidateId}/health?purpose=Revisión de contratación",
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await admin.GetAsync(
            $"/api/v1/candidates/{candidateId}/health", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var log = await admin.GetFromJsonAsync<List<LogBody>>(
            $"/api/v1/health/access-log?candidateId={candidateId}", CancellationToken.None);
        Assert.NotNull(log);
        Assert.Equal(2, log.Count);
        Assert.Contains(log, row => row.Purpose == "Revisión de contratación");

        var latest = log.Single(row => row.Purpose == "Consulta del expediente de salud");
        Assert.Equal(candidateId, latest.CandidateId);
        Assert.Equal(candidateName, latest.CandidateName);
        Assert.NotNull(latest.ActorId);
        Assert.NotNull(latest.ActorName);

        var delete = await admin.DeleteAsync(
            $"/api/v1/health/access-log/{latest.Id}", CancellationToken.None);
        Assert.Contains(delete.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });

        var still = await admin.GetFromJsonAsync<List<LogBody>>(
            $"/api/v1/health/access-log?candidateId={candidateId}", CancellationToken.None);
        Assert.Equal(2, still!.Count);
    }

    [Fact]
    public async Task A_recruiter_and_a_portal_session_cannot_read_the_log()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, _) = await CandidateAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-log-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var recruiterLog = await recruiter.GetAsync("/api/v1/health/access-log", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, recruiterLog.StatusCode);

        var recruiterRecord = await recruiter.GetAsync(
            $"/api/v1/candidates/{candidateId}/health", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, recruiterRecord.StatusCode);

        using var portal = PortalClient(factory, candidateId);
        var portalLog = await portal.GetAsync("/api/v1/health/access-log", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, portalLog.StatusCode);
    }

    [Fact]
    public async Task A_purpose_over_the_limit_is_refused_and_leaves_no_row()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, _) = await CandidateAsync();
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var response = await admin.GetAsync(
            $"/api/v1/candidates/{candidateId}/health?purpose={new string('x', 201)}",
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var log = await admin.GetFromJsonAsync<List<LogBody>>(
            $"/api/v1/health/access-log?candidateId={candidateId}", CancellationToken.None);
        Assert.Empty(log!);
    }

    private async Task<(Guid Id, string Name)> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"Acceso {suffix}";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(name, $"health-log-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, name);
    }

    private HttpClient PortalClient(CanteraApiFactory factory, Guid candidateId)
    {
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(candidateId, _fixture.Login.Id);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record LogBody(
        Guid Id,
        Guid CandidateId,
        string CandidateName,
        Guid? ActorId,
        string? ActorName,
        string Purpose,
        DateTimeOffset OccurredAt);

    private sealed record TokenBody(string AccessToken);
}
