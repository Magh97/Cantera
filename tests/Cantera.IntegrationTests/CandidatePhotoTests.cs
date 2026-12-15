using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-016. The portal and RH upload one photo per candidate: JPEG or PNG, five megabytes and a
/// decoded header. A replacement points the record at the new file and leaves the previous row in
/// storage; a text file and an oversized file are refused.
/// </summary>
public sealed class CandidatePhotoTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=");

    private readonly PostgresFixture _fixture;

    public CandidatePhotoTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_portal_uploads_and_replaces_the_photo_and_serves_the_current_one()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();
        using var client = PortalClient(factory, candidateId);

        var first = await UploadAsync(client, "/api/v1/portal/photo", OnePixelPng, "photo.png");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstPhoto = await first.Content.ReadFromJsonAsync<PhotoBody>(CancellationToken.None);
        Assert.Equal("image/png", firstPhoto!.Mime);
        Assert.True(firstPhoto.SizeBytes > 0);

        var record = await client.GetFromJsonAsync<RecordBody>("/api/v1/portal/record", CancellationToken.None);
        Assert.NotNull(record!.Photo);
        Assert.Equal(firstPhoto.FileId, record.Photo.FileId);

        var downloaded = await client.GetAsync($"/api/v1/portal/photo", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
        Assert.Equal("image/png", downloaded.Content.Headers.ContentType?.MediaType);
        Assert.Equal(OnePixelPng, await downloaded.Content.ReadAsByteArrayAsync(CancellationToken.None));

        var replacement = OnePixelPng.Concat(new byte[] { 0 }).ToArray();
        var second = await UploadAsync(client, "/api/v1/portal/photo", replacement, "photo-2.png");
        var secondPhoto = await second.Content.ReadFromJsonAsync<PhotoBody>(CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.NotEqual(firstPhoto.FileId, secondPhoto!.FileId);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var profile = await db.CandidateProfiles.AsNoTracking().SingleAsync(row => row.CandidateId == candidateId);
        Assert.Equal(secondPhoto.FileId, profile.PhotoFileId);
        Assert.True(await db.StoredFiles.AnyAsync(file => file.Id == firstPhoto.FileId));
        Assert.True(await db.StoredFiles.AnyAsync(file => file.Id == secondPhoto.FileId));
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_text_file_and_an_oversized_file_are_refused_and_rh_can_upload()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();
        using var portal = PortalClient(factory, candidateId);

        var text = await UploadAsync(portal, "/api/v1/portal/photo", "no es una imagen"u8.ToArray(), "photo.png");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, text.StatusCode);
        Assert.Equal(ErrorCodes.FileRejected, (await Error(text)).Code);

        var oversized = new byte[PhotoRules.MaxBytes + 1];
        OnePixelPng.CopyTo(oversized, 0);
        var large = await UploadAsync(portal, "/api/v1/portal/photo", oversized, "photo.png");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, large.StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var recruiter = await _fixture.CreateUserAsync(
            $"photo-rh-{suffix}@login.test", Password, RoleKeys.Recruiter);
        using var rh = await SignedInAsync(factory, recruiter.Email);

        var uploaded = await UploadAsync(rh, $"/api/v1/candidates/{candidateId}/photo", OnePixelPng, "rh.png");
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);

        var served = await rh.GetAsync($"/api/v1/candidates/{candidateId}/photo", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);
    }

    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, string path, byte[] bytes, string fileName)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", fileName);
        return await client.PutAsync(path, form, CancellationToken.None);
    }

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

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

    private async Task<Guid> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Foto {suffix}", $"photo-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var profiles = new EfCandidateProfileDirectory(
            db,
            tenant,
            Sensitive(),
            new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
            _fixture.Clock,
            new AesSecretProtector(PostgresFixture.SigningKey));

        await profiles.SaveAsync(candidate.Id, ProfileData(), CancellationToken.None);

        return candidate.Id;
    }

    private static SensitiveData Sensitive() =>
        new(new AesSecretProtector(PostgresFixture.SigningKey), PostgresFixture.SigningKey);

    private static CandidateProfileData ProfileData() => new(
        Curp: "GALM900515HDFRZSA1",
        Nss: "12345678901",
        BirthDate: new DateOnly(1990, 5, 15),
        Street: "Avenida Reforma",
        ExteriorNumber: "123",
        InteriorNumber: null,
        Neighborhood: "Centro",
        City: "Ciudad de México",
        State: "Ciudad de México",
        PostalCode: "06000",
        EmergencyName: "María López",
        EmergencyRelationship: "Madre",
        EmergencyPhone: "5555555555");

    private sealed record PhotoBody(Guid FileId, string Mime, string FileName, long SizeBytes);

    private sealed record RecordBody(Guid CandidateId, PhotoBody? Photo);

    private sealed record ErrorBody(string Code);

    private sealed record TokenBody(string AccessToken);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
