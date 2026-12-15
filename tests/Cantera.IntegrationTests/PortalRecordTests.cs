using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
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
/// V2-015. The candidate reads its own record with masked identifiers and writes the personal block
/// without ever sending the stored CURP. The first save creates the profile, a later save keeps the
/// identifiers unless they are replaced, and a blocked or erased candidate is refused.
/// </summary>
public sealed class PortalRecordTests : IClassFixture<PostgresFixture>
{
    private const string Curp = "GALM900515HDFRZSA1";
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public PortalRecordTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_record_masks_the_identifiers_and_the_save_keeps_them_when_omitted()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync(withProfile: true);
        using var client = PortalClient(factory, candidateId);

        var record = await client.GetFromJsonAsync<RecordBody>("/api/v1/portal/record", CancellationToken.None);

        var raw = await client.GetStringAsync("/api/v1/portal/record", CancellationToken.None);
        Assert.DoesNotContain(Curp, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678901", raw, StringComparison.Ordinal);

        Assert.NotNull(record);
        Assert.Equal(candidateId, record.CandidateId);
        Assert.True(record.Personal.HasCurp);
        Assert.Equal("GALM****A1", record.Personal.CurpMasked);
        Assert.True(record.Personal.HasNss);
        Assert.Equal("Ciudad de México", record.Personal.City);
        Assert.Equal(20, record.Progress.Percent);
        Assert.Equal(1, record.Progress.Completed);
        Assert.Equal(5, record.Progress.Total);
        Assert.Equal("Foto del candidato", record.NextStep);

        var saved = await client.PutAsJsonAsync(
            "/api/v1/portal/record",
            new
            {
                curp = (string?)null,
                nss = (string?)null,
                birthDate = "1990-05-15",
                street = "Avenida Juárez",
                exteriorNumber = "45",
                interiorNumber = "2",
                neighborhood = "Centro",
                city = "Guadalajara",
                state = "Jalisco",
                postalCode = "44100",
                emergencyName = "María López",
                emergencyRelationship = "Madre",
                emergencyPhone = "3333333333",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var body = await saved.Content.ReadFromJsonAsync<RecordBody>(CancellationToken.None);
        Assert.Equal("Guadalajara", body!.Personal.City);
        Assert.Equal("GALM****A1", body.Personal.CurpMasked);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var profile = await db.CandidateProfiles.AsNoTracking()
            .SingleAsync(row => row.CandidateId == candidateId);
        Assert.Equal(Sensitive().Hash(Curp), profile.CurpHash);
        Assert.StartsWith("enc:v1:", profile.City, StringComparison.Ordinal);
        Assert.Equal(
            "Guadalajara",
            ProtectedText.Reveal(new AesSecretProtector(PostgresFixture.SigningKey), profile.City));

        Assert.True(await db.CandidateEvents.AsNoTracking()
            .AnyAsync(row => row.CandidateId == candidateId && row.Kind == "record.updated"));
        Assert.True(await db.ProcessEvents.AsNoTracking()
            .AnyAsync(row => row.Entity == "candidate" && row.EntityId == candidateId && row.Action == "record.updated"));

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task The_first_save_creates_the_profile_and_correcting_the_curp_moves_the_identity_hash()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync(withProfile: false);
        using var client = PortalClient(factory, candidateId);

        var first = await client.PutAsJsonAsync(
            "/api/v1/portal/record",
            new
            {
                curp = Curp,
                nss = "12345678901",
                birthDate = "1990-05-15",
                street = "Avenida Reforma",
                exteriorNumber = "123",
                interiorNumber = (string?)null,
                neighborhood = "Centro",
                city = "Ciudad de México",
                state = "Ciudad de México",
                postalCode = "06000",
                emergencyName = "María López",
                emergencyRelationship = "Madre",
                emergencyPhone = "5555555555",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<RecordBody>(CancellationToken.None);
        Assert.True(created!.Personal.HasCurp);
        Assert.Equal(20, created.Progress.Percent);

        var corrected = Curp[..17] + "2";
        var second = await client.PutAsJsonAsync(
            "/api/v1/portal/record",
            new
            {
                curp = corrected,
                nss = (string?)null,
                birthDate = "1990-05-15",
                street = "Avenida Reforma",
                exteriorNumber = "123",
                interiorNumber = (string?)null,
                neighborhood = "Centro",
                city = "Ciudad de México",
                state = "Ciudad de México",
                postalCode = "06000",
                emergencyName = "María López",
                emergencyRelationship = "Madre",
                emergencyPhone = "5555555555",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var profile = await db.CandidateProfiles.AsNoTracking()
            .SingleAsync(row => row.CandidateId == candidateId);
        var identity = await db.CandidatePortalIdentities.AsNoTracking()
            .SingleAsync(row => row.CandidateId == candidateId);

        Assert.Equal(Sensitive().Hash(corrected), profile.CurpHash);
        Assert.Equal(Sensitive().Hash(corrected), identity.CurpHash);
        Assert.Equal(corrected, Sensitive().Reveal(profile.CurpCiphertext));

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task The_progress_route_returns_the_same_sections_and_next_step()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync(withProfile: true);
        using var client = PortalClient(factory, candidateId);

        var progress = await client.GetFromJsonAsync<ProgressEnvelope>(
            "/api/v1/portal/progress", CancellationToken.None);

        Assert.NotNull(progress);
        Assert.Equal(20, progress.Progress.Percent);
        Assert.Equal(1, progress.Progress.Completed);
        Assert.Equal(5, progress.Progress.Total);
        Assert.Equal("Foto del candidato", progress.NextStep);
        Assert.Equal("pending", progress.Progress.Sections.Single(section => section.Key == "photo").Status);
    }

    [Fact]
    public async Task Rh_reads_the_record_masked_even_when_the_candidate_is_blocked()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync(withProfile: true);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"record-rh-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.RhManager);
        using var rh = await SignedInAsync(factory, email);

        var raw = await rh.GetStringAsync(
            $"/api/v1/candidates/{candidateId}/record", CancellationToken.None);
        Assert.DoesNotContain(Curp, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678901", raw, StringComparison.Ordinal);
        Assert.Contains("GALM****A1", raw, StringComparison.Ordinal);

        var record = await rh.GetFromJsonAsync<RecordBody>(
            $"/api/v1/candidates/{candidateId}/record", CancellationToken.None);

        Assert.NotNull(record);
        Assert.Equal("GALM****A1", record.Personal.CurpMasked);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var candidate = await db.Candidates.SingleAsync(row => row.Id == candidateId);
            candidate.Blocked = true;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var stillReadable = await rh.GetFromJsonAsync<RecordBody>(
            $"/api/v1/candidates/{candidateId}/record", CancellationToken.None);
        Assert.NotNull(stillReadable);

        var requesterEmail = $"record-requester-{suffix}@login.test";
        await _fixture.CreateUserAsync(requesterEmail, Password, RoleKeys.Requester);
        using var requester = await SignedInAsync(factory, requesterEmail);
        var forbidden = await requester.GetAsync(
            $"/api/v1/candidates/{candidateId}/record", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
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

    [Fact]
    public async Task A_blocked_candidate_is_refused_and_an_erased_one_loses_the_record()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var blockedId = await CandidateAsync(withProfile: true);
        using var blockedClient = PortalClient(factory, blockedId);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var candidate = await db.Candidates.SingleAsync(row => row.Id == blockedId);
            candidate.Blocked = true;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var blocked = await blockedClient.GetAsync("/api/v1/portal/record", CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
        Assert.Equal(ErrorCodes.CandidateBlocked, (await Error(blocked)).Code);

        var erasedId = await CandidateAsync(withProfile: true);
        using var erasedClient = PortalClient(factory, erasedId);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var candidate = await db.Candidates.SingleAsync(row => row.Id == erasedId);
            candidate.Anonymize(_fixture.Clock.UtcNow);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var erased = await erasedClient.GetAsync("/api/v1/portal/record", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, erased.StatusCode);
        Assert.Equal(ErrorCodes.Unauthorized, (await Error(erased)).Code);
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

    private async Task<Guid> CandidateAsync(bool withProfile)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var candidate = new Candidate
            {
                TenantId = _fixture.Login.Id,
                LastActivityAt = _fixture.Clock.UtcNow,
            };
            candidate.Register($"Expediente {suffix}", $"record-{suffix}@example.test", phone: null);
            db.Candidates.Add(candidate);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            if (withProfile)
            {
                var tenant = Tenant();
                var profiles = new EfCandidateProfileDirectory(
                    db,
                    tenant,
                    Sensitive(),
                    new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
                    _fixture.Clock,
                    new AesSecretProtector(PostgresFixture.SigningKey));

                await profiles.SaveAsync(candidate.Id, ProfileData(), CancellationToken.None);
            }

            return candidate.Id;
        }
    }

    private CurrentTenant Tenant()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        return tenant;
    }

    private static SensitiveData Sensitive() =>
        new(new AesSecretProtector(PostgresFixture.SigningKey), PostgresFixture.SigningKey);

    private static CandidateProfileData ProfileData() => new(
        Curp: Curp,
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

    private sealed record RecordBody(
        Guid CandidateId,
        PersonalBody Personal,
        ProgressBody Progress,
        string NextStep);

    private sealed record PersonalBody(
        string? CurpMasked,
        bool HasCurp,
        string? NssMasked,
        bool HasNss,
        string? City);

    private sealed record ProgressBody(int Percent, int Completed, int Total);

    private sealed record ErrorBody(string Code);

    private sealed record ProgressEnvelope(ProgressData Progress, string NextStep);

    private sealed record ProgressData(int Percent, int Completed, int Total, List<SectionData> Sections);

    private sealed record SectionData(string Key, string Status);

    private sealed record TokenBody(string AccessToken);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
