using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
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
/// V2-021. RH issues the portal link and gets it back even without SMTP. The link opens the portal
/// with the access id and the CURP; an explicit reissue invalidates the previous link, and an expired
/// one is replaced instead of sent again.
/// </summary>
public sealed class PortalAccessTests : IClassFixture<PostgresFixture>
{
    private const string Curp = "GALM900515HDFRZSA1";
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public PortalAccessTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Rh_issues_the_link_and_a_reissue_invalidates_the_previous_one()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();
        using var rh = await RhClientAsync(factory);

        var issued = await PostAsync(rh, candidateId, reissue: false);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);

        var first = await issued.Content.ReadFromJsonAsync<AccessBody>(CancellationToken.None);
        Assert.Contains("/portal#acceso=", first!.Link);
        Assert.DoesNotContain("?", first.Link, StringComparison.Ordinal);
        Assert.Contains(first.AccessId.ToString("D"), first.Link);
        Assert.False(first.EmailSent);
        Assert.EndsWith("@example.test", first.Recipient, StringComparison.Ordinal);

        using var portal = factory.CreateClient();
        var login = await portal.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = first.AccessId, curp = Curp },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var firstToken = (await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;

        var reissued = await PostAsync(rh, candidateId, reissue: true);
        var second = await reissued.Content.ReadFromJsonAsync<AccessBody>(CancellationToken.None);
        Assert.NotEqual(first.AccessId, second!.AccessId);

        // S-06. The portal token signed with the old access id stops opening the portal at once.
        using var stalePortal = factory.CreateClient();
        stalePortal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", firstToken);
        var stale = await stalePortal.GetAsync("/api/v1/portal/documents", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        var old = await portal.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = first.AccessId, curp = Curp },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);

        var current = await portal.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = second.AccessId, curp = Curp },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
    }

    [Fact]
    public async Task An_expired_link_is_replaced_and_a_requester_cannot_issue_one()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();
        using var rh = await RhClientAsync(factory);

        var first = await (await PostAsync(rh, candidateId, reissue: false))
            .Content.ReadFromJsonAsync<AccessBody>(CancellationToken.None);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var identity = await db.CandidatePortalIdentities.SingleAsync(row => row.CandidateId == candidateId);
            identity.ExpiresAt = _fixture.Clock.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var replaced = await (await PostAsync(rh, candidateId, reissue: false))
            .Content.ReadFromJsonAsync<AccessBody>(CancellationToken.None);
        Assert.NotEqual(first!.AccessId, replaced!.AccessId);
        Assert.True(replaced.ExpiresAt > _fixture.Clock.UtcNow);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"access-requester-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Requester);
        using var requester = await SignedInAsync(factory, email);

        var forbidden = await PostAsync(requester, candidateId, reissue: false);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task A_legacy_sha256_curp_hash_is_upgraded_on_the_first_portal_sign_in()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();
        using var rh = await RhClientAsync(factory);

        var issued = await (await PostAsync(rh, candidateId, reissue: false))
            .Content.ReadFromJsonAsync<AccessBody>(CancellationToken.None);
        var legacy = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Curp)));

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var profile = await db.CandidateProfiles.SingleAsync(row => row.CandidateId == candidateId);
            profile.CurpHash = legacy;
            var identity = await db.CandidatePortalIdentities.SingleAsync(row => row.CandidateId == candidateId);
            identity.CurpHash = legacy;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var portal = factory.CreateClient();
        var login = await portal.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = issued!.AccessId, curp = Curp },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var profileHash = await db.CandidateProfiles.AsNoTracking()
                .Where(row => row.CandidateId == candidateId)
                .Select(row => row.CurpHash)
                .SingleAsync();
            var identityHash = await db.CandidatePortalIdentities.AsNoTracking()
                .Where(row => row.CandidateId == candidateId)
                .Select(row => row.CurpHash)
                .SingleAsync();

            Assert.StartsWith("h1:", profileHash, StringComparison.Ordinal);
            Assert.StartsWith("h1:", identityHash, StringComparison.Ordinal);
            Assert.NotEqual(legacy, profileHash);
            await transaction.CommitAsync();
        }
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid candidateId, bool reissue) =>
        client.PostAsJsonAsync(
            $"/api/v1/candidates/{candidateId}/portal-access",
            new { reissue },
            CancellationToken.None);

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
        candidate.Register($"Acceso {suffix}", $"portal-access-{suffix}@example.test", phone: null);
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

    private async Task<HttpClient> RhClientAsync(CanteraApiFactory factory)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"access-rh-{suffix}@login.test";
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

    private sealed record AccessBody(
        Guid CandidateId,
        Guid AccessId,
        string Link,
        DateTimeOffset ExpiresAt,
        bool EmailSent,
        string Recipient);

    private sealed record TokenBody(string AccessToken);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
