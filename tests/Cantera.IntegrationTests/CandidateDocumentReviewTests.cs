using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-019. RH reads the checklist, rejects a document only with a reason and approves it later;
/// the candidate sees the status and the reason in the portal, and an account without the role is
/// refused.
/// </summary>
public sealed class CandidateDocumentReviewTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public CandidateDocumentReviewTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Rh_rejects_with_a_reason_then_approves_and_the_portal_sees_it()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, documentId) = await SeedAsync("review");
        using var rh = await RhClientAsync(factory);

        var checklist = await rh.GetFromJsonAsync<ChecklistBody>(
            $"/api/v1/candidates/{candidateId}/documents", CancellationToken.None);

        Assert.NotNull(checklist);
        var item = Assert.Single(checklist.Items, row => row.DocumentTypeId != Guid.Empty && row.Status == "pending");
        Assert.NotNull(item.FileName);

        var empty = await rh.PostAsJsonAsync(
            $"/api/v1/candidates/{candidateId}/documents/{documentId}/review",
            new { decision = "reject", reason = "" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
        Assert.Equal("reason", (await Error(empty)).Field);

        var rejected = await rh.PostAsJsonAsync(
            $"/api/v1/candidates/{candidateId}/documents/{documentId}/review",
            new { decision = "reject", reason = "Ilegible" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var rejectedBody = await rejected.Content.ReadFromJsonAsync<DocumentBody>(CancellationToken.None);
        Assert.Equal("rejected", rejectedBody!.Status);
        Assert.Equal("Ilegible", rejectedBody.Reason);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            Assert.True(await db.NotificationLog.AsNoTracking().AnyAsync(row =>
                row.TemplateKey == "candidate.document.rejected" && row.SubjectRef == documentId));
            await transaction.CommitAsync();
        }

        using var portal = PortalClient(factory, candidateId);
        var record = await portal.GetFromJsonAsync<RecordBody>("/api/v1/portal/record", CancellationToken.None);
        Assert.Contains(record!.Documents, row => row.Status == "rejected" && row.Reason == "Ilegible");

        var approved = await rh.PostAsJsonAsync(
            $"/api/v1/candidates/{candidateId}/documents/{documentId}/review",
            new { decision = "approve" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var approvedBody = await approved.Content.ReadFromJsonAsync<DocumentBody>(CancellationToken.None);
        Assert.Equal("approved", approvedBody!.Status);
        Assert.Null(approvedBody.Reason);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            Assert.True(await db.NotificationLog.AsNoTracking().AnyAsync(row =>
                row.TemplateKey == "candidate.document.approved" && row.SubjectRef == documentId));
            await transaction.CommitAsync();
        }

        var after = await portal.GetFromJsonAsync<RecordBody>("/api/v1/portal/record", CancellationToken.None);
        Assert.Contains(after!.Documents, row => row.Status == "approved");
    }

    [Fact]
    public async Task A_recruiter_cannot_review_and_a_document_of_another_candidate_is_not_found()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, _) = await SeedAsync("other-review");
        var (_, foreignDocumentId) = await SeedAsync("foreign");

        var suffix = Guid.NewGuid().ToString("N")[..6];
        await _fixture.CreateUserAsync($"review-requester-{suffix}@login.test", Password, RoleKeys.Requester);
        using var requester = await SignedInAsync(factory, $"review-requester-{suffix}@login.test");

        var forbidden = await requester.PostAsJsonAsync(
            $"/api/v1/candidates/{candidateId}/documents/{foreignDocumentId}/review",
            new { decision = "approve" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var rh = await RhClientAsync(factory);
        var missing = await rh.PostAsJsonAsync(
            $"/api/v1/candidates/{candidateId}/documents/{foreignDocumentId}/review",
            new { decision = "approve" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(ErrorCodes.NotFound, (await Error(missing)).Code);
    }

    private async Task<(Guid CandidateId, Guid DocumentId)> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(
            $"Revisión {prefix} {Guid.NewGuid():N}"[..20],
            $"review-{prefix}-{Guid.NewGuid():N}@example.test",
            phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var type = await db.DocumentTypes.AsNoTracking().SingleAsync(row => row.Key == "identification");
        var file = new StoredFile
        {
            TenantId = _fixture.Login.Id,
            StorageKey = $"tests/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 128,
            Mime = "application/pdf",
            OriginalName = "identificacion.pdf",
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        var document = CandidateDocument.Create(
            _fixture.Login.Id, candidate.Id, type.Id, file.Id, 1, _fixture.Clock.UtcNow);
        db.CandidateDocuments.Add(document);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, document.Id);
    }

    private HttpClient PortalClient(CanteraApiFactory factory, Guid candidateId)
    {
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(candidateId, _fixture.Login.Id);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private async Task<HttpClient> RhClientAsync(CanteraApiFactory factory)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"reviewer-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.RhManager);
        return await SignedInAsync(factory, email);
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

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

    private sealed record ChecklistBody(int Required, int Approved, int Rejected, int Pending, List<ChecklistItem> Items);

    private sealed record ChecklistItem(Guid DocumentTypeId, string? Status, string? Reason, string? FileName);

    private sealed record DocumentBody(Guid Id, string Status, string? Reason, short Version);

    private sealed record PortalDocument(string Status, string? Reason);

    private sealed record RecordBody(List<PortalDocument> Documents);

    private sealed record ErrorBody(string Code, string? Field);

    private sealed record TokenBody(string AccessToken);
}
