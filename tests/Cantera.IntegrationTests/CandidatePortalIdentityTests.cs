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
/// V2-012. The portal identity is one row per candidate, carries the CURP hash the profile wrote,
/// verifies with a fixed-time comparison, locks after five failures and survives a reissue with a
/// new access id. The access is born with the candidate.
/// </summary>
public sealed class CandidatePortalIdentityTests : IClassFixture<PostgresFixture>
{
    private const string Curp = "GALM900515HDFRZSA1";

    private readonly PostgresFixture _fixture;

    public CandidatePortalIdentityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_identity_verifies_the_curp_and_locks_after_five_failures()
    {
        var start = _fixture.Clock.UtcNow;
        var candidateId = await CandidateAsync();
        await SaveProfileAsync(candidateId);

        var identity = await EnsureAsync(candidateId);
        Assert.True(identity.HasCurp);
        Assert.True(identity.AccessId != Guid.Empty);
        Assert.True(identity.ExpiresAt > _fixture.Clock.UtcNow);

        try
        {
            var verified = await VerifyAsync(identity.AccessId, Curp);
            Assert.Equal(candidateId, verified);

            for (var attempt = 0; attempt < CandidatePortalIdentity.MaxFailedAttempts; attempt++)
            {
                var wrong = await Assert.ThrowsAsync<DomainException>(
                    () => VerifyAsync(identity.AccessId, "GALM900515HDFRZSA2"));
                Assert.Equal(ErrorCodes.Unauthorized, wrong.Code);
            }

            var locked = await Assert.ThrowsAsync<DomainException>(
                () => VerifyAsync(identity.AccessId, Curp));
            Assert.Equal(ErrorCodes.AccountLocked, locked.Code);
            Assert.NotNull(locked.RetryAfterSeconds);

            _fixture.Clock.Advance(CandidatePortalIdentity.LockoutWindow + TimeSpan.FromMinutes(1));

            var afterLock = await VerifyAsync(identity.AccessId, Curp);
            Assert.Equal(candidateId, afterLock);
        }
        finally
        {
            _fixture.Clock.UtcNow = start;
        }
    }

    [Fact]
    public async Task A_reissue_replaces_the_access_id_and_an_expired_access_is_refused()
    {
        var candidateId = await CandidateAsync();
        await SaveProfileAsync(candidateId);

        var first = await EnsureAsync(candidateId);
        var reissued = await ReissueAsync(candidateId);

        Assert.NotEqual(first.AccessId, reissued.AccessId);

        var old = await Assert.ThrowsAsync<DomainException>(
            () => VerifyAsync(first.AccessId, Curp));
        Assert.Equal(ErrorCodes.Unauthorized, old.Code);

        Assert.Equal(candidateId, await VerifyAsync(reissued.AccessId, Curp));

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var row = await db.CandidatePortalIdentities.SingleAsync(identity => identity.CandidateId == candidateId);
            row.ExpiresAt = _fixture.Clock.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var expired = await Assert.ThrowsAsync<DomainException>(
            () => VerifyAsync(reissued.AccessId, Curp));
        Assert.Equal(ErrorCodes.Unauthorized, expired.Code);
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
        candidate.Register($"Portal {suffix}", $"portal-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private async Task SaveProfileAsync(Guid candidateId)
    {
        await using var db = _fixture.CreateContext();
        var tenant = Tenant();
        var directory = new EfCandidateProfileDirectory(
            db,
            tenant,
            Sensitive(),
            new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
            _fixture.Clock,
            new AesSecretProtector(PostgresFixture.SigningKey));

        await directory.SaveAsync(candidateId, ProfileData(), CancellationToken.None);
    }

    private async Task<CandidatePortalIdentityView> EnsureAsync(Guid candidateId)
    {
        await using var db = _fixture.CreateContext();
        return await IdentityDirectory(db).EnsureAsync(candidateId, CancellationToken.None);
    }

    private async Task<CandidatePortalIdentityView> ReissueAsync(Guid candidateId)
    {
        await using var db = _fixture.CreateContext();
        return await IdentityDirectory(db).ReissueAsync(candidateId, CancellationToken.None);
    }

    private async Task<Guid> VerifyAsync(Guid accessId, string curp)
    {
        await using var db = _fixture.CreateContext();
        return await IdentityDirectory(db).VerifyAsync(accessId, curp, CancellationToken.None);
    }

    private EfCandidatePortalIdentityDirectory IdentityDirectory(CanteraDbContext db)
    {
        var tenant = Tenant();

        return new EfCandidatePortalIdentityDirectory(
            db,
            tenant,
            Sensitive(),
            new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
            _fixture.Clock);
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

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
