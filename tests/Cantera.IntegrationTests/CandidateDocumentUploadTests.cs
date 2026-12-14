using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-018. The portal and RH upload a pending version of a type the checklist asks for. The bytes
/// are validated against the extension, the same content is stored once and a second version
/// supersedes the first; an approved version needs a reason to be replaced.
/// </summary>
public sealed class CandidateDocumentUploadTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public CandidateDocumentUploadTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_portal_creates_versions_dedupes_the_file_and_refuses_an_unasked_type()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, identification, _, other) = await CandidateAsync();
        using var client = PortalClient(factory, candidateId);
        var bytes = Pdf("primera");

        var first = await UploadAsync(client, "/api/v1/portal/documents", identification, bytes, "identificacion.pdf");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstBody = await first.Content.ReadFromJsonAsync<DocumentBody>(CancellationToken.None);
        Assert.Equal(1, firstBody!.Version);
        Assert.Equal("pending", firstBody.Status);

        var second = await UploadAsync(client, "/api/v1/portal/documents", identification, bytes, "identificacion.pdf");
        var secondBody = await second.Content.ReadFromJsonAsync<DocumentBody>(CancellationToken.None);
        Assert.Equal(2, secondBody!.Version);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            Assert.Equal(2, await db.CandidateDocuments.CountAsync(row => row.CandidateId == candidateId));
            Assert.Equal(1, await db.CandidateDocuments.CountAsync(row =>
                row.CandidateId == candidateId && row.Current));
            Assert.Equal(1, await db.StoredFiles.CountAsync(file => file.Sha256 == Sha(bytes)));
            await transaction.CommitAsync();
        }

        var unasked = await UploadAsync(client, "/api/v1/portal/documents", other, Pdf("otro"), "otro.pdf");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unasked.StatusCode);
        Assert.Equal("documentTypeId", (await Error(unasked)).Field);

        var fake = await UploadAsync(
            client,
            "/api/v1/portal/documents",
            identification,
            Encoding.UTF8.GetBytes("no es un pdf"),
            "identificacion.pdf");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, fake.StatusCode);
        Assert.Equal(ErrorCodes.FileRejected, (await Error(fake)).Code);
    }

    [Fact]
    public async Task Concurrent_identical_uploads_never_answer_500()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, identification, _, _) = await CandidateAsync();
        using var client = PortalClient(factory, candidateId);
        var bytes = Pdf($"concurrente-{Guid.NewGuid():N}");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            UploadAsync(client, "/api/v1/portal/documents", identification, bytes, "identificacion.pdf")));

        Assert.All(
            responses,
            response => Assert.True(
                response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
                $"unexpected {response.StatusCode}"));
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_approved_document_needs_a_reason_and_rh_can_upload()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, identification, addressProof, _) = await CandidateAsync();
        using var client = PortalClient(factory, candidateId);

        await ApproveAsync(candidateId, identification);

        var noReason = await UploadAsync(
            client, "/api/v1/portal/documents", identification, Pdf("reemplazo"), "identificacion.pdf");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noReason.StatusCode);
        Assert.Equal("reason", (await Error(noReason)).Field);

        var withReason = await UploadAsync(
            client, "/api/v1/portal/documents", identification, Pdf("reemplazo"), "identificacion.pdf", "Corrección");
        Assert.Equal(HttpStatusCode.OK, withReason.StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var current = await db.CandidateDocuments.AsNoTracking()
                .SingleAsync(row => row.CandidateId == candidateId
                    && row.DocumentTypeId == identification
                    && row.Current);
            Assert.Equal(CandidateDocumentStatus.Pending, current.Status);
            Assert.Equal(2, current.Version);
            await transaction.CommitAsync();
        }

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var recruiter = await _fixture.CreateUserAsync(
            $"documents-rh-{suffix}@login.test", Password, RoleKeys.Recruiter);
        using var rh = await SignedInAsync(factory, recruiter.Email);

        var uploaded = await UploadAsync(
            rh,
            $"/api/v1/candidates/{candidateId}/documents",
            addressProof,
            Pdf("rh"),
            "comprobante.pdf");

        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var body = await uploaded.Content.ReadFromJsonAsync<DocumentBody>(CancellationToken.None);
        Assert.Equal("pending", body!.Status);
    }

    private async Task ApproveAsync(Guid candidateId, Guid documentTypeId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var file = new StoredFile
        {
            TenantId = _fixture.Login.Id,
            StorageKey = $"tests/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 128,
            Mime = "application/pdf",
            OriginalName = "aprobado.pdf",
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        var reviewer = await db.UserAccounts.Select(user => user.Id).FirstAsync();
        var document = CandidateDocument.Create(
            _fixture.Login.Id, candidateId, documentTypeId, file.Id, 1, _fixture.Clock.UtcNow);
        document.Approve(reviewer, _fixture.Clock.UtcNow);
        db.CandidateDocuments.Add(document);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<(Guid CandidateId, Guid Identification, Guid AddressProof, Guid Other)> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Carga {suffix}", $"upload-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);

        var types = await db.DocumentTypes.AsNoTracking()
            .Where(type => type.Key == "identification" || type.Key == "address_proof" || type.Key == "other")
            .ToListAsync();

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (
            candidate.Id,
            types.Single(type => type.Key == "identification").Id,
            types.Single(type => type.Key == "address_proof").Id,
            types.Single(type => type.Key == "other").Id);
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

    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client,
        string path,
        Guid documentTypeId,
        byte[] bytes,
        string fileName,
        string? reason = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(documentTypeId.ToString("D")), "documentTypeId");

        if (reason is not null)
        {
            form.Add(new StringContent(reason), "reason");
        }

        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);

        return await client.PostAsync(path, form, CancellationToken.None);
    }

    private static byte[] Pdf(string marker) =>
        Encoding.ASCII.GetBytes($"%PDF-1.7 documento {marker} {Guid.NewGuid():N}");

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

    private sealed record DocumentBody(Guid Id, Guid DocumentTypeId, short Version, string Status, string? Reason);

    private sealed record ErrorBody(string Code, string? Field);

    private sealed record TokenBody(string AccessToken);
}
