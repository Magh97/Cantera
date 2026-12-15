using System.Net;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-014. The portal sign-in takes the access id and the CURP, answers the same way for an
/// unknown access and a wrong CURP, locks after five failures and hands back the twelve-hour
/// portal bearer that opens the portal session.
/// </summary>
public sealed class PortalAuthTests : IClassFixture<PostgresFixture>
{
    private const string Curp = "GALM900515HDFRZSA1";

    private readonly PostgresFixture _fixture;

    public PortalAuthTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_valid_access_returns_the_portal_bearer_and_opens_the_session()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var candidateId = await CandidateAsync();
        var accessId = await IdentityAsync(candidateId);

        var response = await client.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId, curp = Curp },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AuthBody>(CancellationToken.None);
        Assert.False(string.IsNullOrWhiteSpace(body!.AccessToken));
        Assert.Equal(12 * 60 * 60, body.ExpiresIn);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", body.AccessToken);

        var session = await client.GetFromJsonAsync<SessionBody>("/api/v1/portal/session", CancellationToken.None);
        Assert.Equal(candidateId, session!.CandidateId);
    }

    [Fact]
    public async Task A_wrong_curp_and_an_unknown_access_answer_the_same_and_five_failures_lock()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var candidateId = await CandidateAsync();
        var accessId = await IdentityAsync(candidateId);

        var wrong = await AuthAsync(client, accessId, "GALM900515HDFRZSA2");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(ErrorCodes.Unauthorized, (await ErrorAsync(wrong)).Code);

        var unknown = await AuthAsync(client, Guid.NewGuid(), Curp);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(ErrorCodes.Unauthorized, (await ErrorAsync(unknown)).Code);

        var empty = await client.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = Guid.Empty, curp = string.Empty },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, empty.StatusCode);

        var start = _fixture.Clock.UtcNow;

        try
        {
            for (var attempt = 0; attempt < CandidatePortalIdentity.MaxFailedAttempts; attempt++)
            {
                var failure = await AuthAsync(client, accessId, "GALM900515HDFRZSA2");
                Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
            }

            var locked = await AuthAsync(client, accessId, Curp);
            Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
            Assert.Equal(ErrorCodes.AccountLocked, (await ErrorAsync(locked)).Code);
            Assert.NotNull(locked.Headers.RetryAfter);

            _fixture.Clock.Advance(CandidatePortalIdentity.LockoutWindow + TimeSpan.FromMinutes(1));

            var afterLock = await AuthAsync(client, accessId, Curp);
            Assert.Equal(HttpStatusCode.OK, afterLock.StatusCode);
        }
        finally
        {
            _fixture.Clock.UtcNow = start;
        }
    }

    private static async Task<HttpResponseMessage> AuthAsync(HttpClient client, Guid accessId, string curp) =>
        await client.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId, curp },
            CancellationToken.None);

    [Fact]
    public async Task The_first_access_enrolls_the_curp_and_opens_the_record()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var (candidateId, accessId) = await BareCandidateAsync();

        var login = await client.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId, curp = Curp },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<AuthBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", body!.AccessToken);

        var saved = await client.PutAsJsonAsync(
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

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var checklist = await client.GetFromJsonAsync<ChecklistBody>(
            "/api/v1/portal/documents", CancellationToken.None);
        Assert.NotNull(checklist);
        Assert.Equal(5, checklist.Required);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var identity = await db.CandidatePortalIdentities.AsNoTracking()
            .SingleAsync(row => row.CandidateId == candidateId);
        Assert.Equal(Sensitive().Hash(Curp), identity.CurpHash);
        await transaction.CommitAsync();
    }

    private static async Task<ErrorBody> ErrorAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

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
        candidate.Register($"Acceso {suffix}", $"access-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var profileDb = _fixture.CreateContext();
        var tenant = Tenant();
        var profiles = new EfCandidateProfileDirectory(
            profileDb,
            tenant,
            Sensitive(),
            new EfAuditWriter(profileDb, new Actor(Guid.NewGuid()), tenant),
            _fixture.Clock,
            new AesSecretProtector(PostgresFixture.SigningKey));

        await profiles.SaveAsync(candidate.Id, ProfileData(), CancellationToken.None);

        return candidate.Id;
    }

    private async Task<(Guid CandidateId, Guid AccessId)> BareCandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Primer acceso {suffix}", $"first-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var identity = CandidatePortalIdentity.Create(
            _fixture.Login.Id, candidate.Id, curpHash: null, _fixture.Clock.UtcNow);
        db.CandidatePortalIdentities.Add(identity);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, identity.AccessId);
    }

    private async Task<Guid> IdentityAsync(Guid candidateId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var identity = await db.CandidatePortalIdentities.AsNoTracking()
            .SingleAsync(row => row.CandidateId == candidateId);
        await transaction.CommitAsync();
        return identity.AccessId;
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

    private sealed record AuthBody(string AccessToken, int ExpiresIn);

    private sealed record SessionBody(Guid CandidateId);

    private sealed record ChecklistBody(int Required);

    private sealed record ErrorBody(string Code);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
