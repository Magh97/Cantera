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
/// V2-011. The profile is one row per candidate, the CURP and NSS leave as a hash and a ciphertext,
/// a malformed CURP or an underage birth date is refused with its field, and an erased candidate
/// cannot receive a profile again.
/// </summary>
public sealed class CandidateProfileTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public CandidateProfileTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_profile_is_created_once_and_the_sensitive_values_are_not_stored_in_clear()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();

        await using var db = _fixture.CreateContext();
        var directory = Directory(db);
        var data = ValidData();

        var created = await directory.SaveAsync(candidateId, data, CancellationToken.None);

        Assert.Equal(candidateId, created.CandidateId);
        Assert.Equal(data.Curp, created.Curp);
        Assert.Equal("GALM****A1", created.CurpMasked);
        Assert.Equal(data.Nss, created.Nss);
        Assert.Equal(data.City, created.City);

        await using (var read = _fixture.CreateContext())
        {
            await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);
            var row = await read.CandidateProfiles.AsNoTracking()
                .SingleAsync(profile => profile.CandidateId == candidateId);

            Assert.NotEqual(data.Curp, row.CurpCiphertext);
            Assert.NotEqual(data.Nss, row.NssCiphertext);
            var sensitive = Sensitive();
            Assert.StartsWith("h1:", row.CurpHash, StringComparison.Ordinal);
            Assert.True(row.CurpHash.Length <= 64);
            Assert.True(sensitive.VerifyHash(data.Curp, row.CurpHash));
            Assert.NotEqual(data.Curp, row.CurpHash);

            Assert.Equal(data.Curp, sensitive.Reveal(row.CurpCiphertext));
            Assert.Equal(data.Nss, sensitive.Reveal(row.NssCiphertext));

            await transaction.CommitAsync();
        }

        var updated = await directory.SaveAsync(
            candidateId,
            data with { City = "Guadalajara", InteriorNumber = "B" },
            CancellationToken.None);

        Assert.Equal("Guadalajara", updated.City);
        Assert.Equal("B", updated.InteriorNumber);

        await using (var read = _fixture.CreateContext())
        {
            await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);
            Assert.Equal(1, await read.CandidateProfiles.CountAsync(profile => profile.CandidateId == candidateId));
            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task A_malformed_curp_an_underage_birth_date_and_an_erased_candidate_are_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();

        await using var db = _fixture.CreateContext();
        var directory = Directory(db);
        var data = ValidData();

        var malformed = await Assert.ThrowsAsync<DomainException>(
            () => directory.SaveAsync(candidateId, data with { Curp = "NO-ES-CURP" }, CancellationToken.None));
        Assert.Equal(ErrorCodes.ValidationFailed, malformed.Code);
        Assert.Equal("curp", malformed.Field);

        var mismatch = await Assert.ThrowsAsync<DomainException>(
            () => directory.SaveAsync(
                candidateId,
                data with { Curp = "GALM900516HDFRZSA1" },
                CancellationToken.None));
        Assert.Equal("birthDate", mismatch.Field);

        var underageDate = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime).AddYears(-17);
        var underage = await Assert.ThrowsAsync<DomainException>(
            () => directory.SaveAsync(
                candidateId,
                data with
                {
                    BirthDate = underageDate,
                    Curp = $"GALM{underageDate:yyMMdd}HDFRZSA1",
                },
                CancellationToken.None));
        Assert.Equal("birthDate", underage.Field);

        await using (var write = _fixture.CreateContext())
        {
            await using var transaction = await write.BeginTenantTransactionAsync(_fixture.Login.Id);
            var candidate = await write.Candidates.SingleAsync(row => row.Id == candidateId);
            candidate.Anonymize(_fixture.Clock.UtcNow);
            await write.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var erased = await Assert.ThrowsAsync<DomainException>(
            () => directory.SaveAsync(candidateId, data, CancellationToken.None));
        Assert.Equal(ErrorCodes.Conflict, erased.Code);
    }

    private EfCandidateProfileDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);

        return new EfCandidateProfileDirectory(
            db,
            tenant,
            Sensitive(),
            new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
            _fixture.Clock,
            new AesSecretProtector(PostgresFixture.SigningKey));
    }

    private static SensitiveData Sensitive() =>
        new(new AesSecretProtector(PostgresFixture.SigningKey), PostgresFixture.SigningKey);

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
        candidate.Register($"Perfil {suffix}", $"profile-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private static CandidateProfileData ValidData() => new(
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

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
