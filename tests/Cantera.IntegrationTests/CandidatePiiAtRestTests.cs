using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// G7. The candidate phone and the profile address/emergency contact are sealed at rest with
/// AES-GCM; the views get the clear values back, and rows written before the change stay readable.
/// </summary>
public sealed class CandidatePiiAtRestTests : IClassFixture<PostgresFixture>
{
    private const string Curp = "GALM900515HDFRZSA1";

    private readonly PostgresFixture _fixture;

    public CandidatePiiAtRestTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_phone_and_profile_contact_fields_are_encrypted_at_rest_and_legacy_rows_read()
    {
        var candidateId = await CandidateAsync("5512345678");
        var protector = new AesSecretProtector(PostgresFixture.SigningKey);

        await using (var db = _fixture.CreateContext())
        {
            var tenant = new CurrentTenant();
            tenant.Bind(_fixture.Login.Id);
            var directory = new EfCandidateDirectory(db, tenant, _fixture.Clock, protector);

            var detail = await directory.UpdateContactAsync(
                candidateId,
                "Persona PII",
                $"pii-{candidateId:N}@example.test",
                "5512345678",
                blocked: null,
                _fixture.Clock.UtcNow,
                CancellationToken.None);
            Assert.Equal("5512345678", detail.Phone);
        }

        await using (var read = _fixture.CreateContext())
        {
            await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);
            var row = await read.Candidates.AsNoTracking().SingleAsync(candidate => candidate.Id == candidateId);
            Assert.StartsWith("enc:v1:", row.Phone, StringComparison.Ordinal);
            Assert.DoesNotContain("5512345678", row.Phone, StringComparison.Ordinal);
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var tenant = new CurrentTenant();
            tenant.Bind(_fixture.Login.Id);
            var directory = new EfCandidateDirectory(db, tenant, _fixture.Clock, protector);
            var readBack = await directory.GetAsync(candidateId, CancellationToken.None);
            Assert.Equal("5512345678", readBack!.Phone);
        }

        var legacyCandidateId = await CandidateAsync("legacy-phone");
        await using (var db = _fixture.CreateContext())
        {
            var tenant = new CurrentTenant();
            tenant.Bind(_fixture.Login.Id);
            var directory = new EfCandidateDirectory(db, tenant, _fixture.Clock, protector);
            var legacy = await directory.GetAsync(legacyCandidateId, CancellationToken.None);
            Assert.Equal("legacy-phone", legacy!.Phone);
        }

        var profileCandidateId = await CandidateAsync(phone: null);
        await using (var db = _fixture.CreateContext())
        {
            var directory = ProfileDirectory(db, protector);
            var saved = await directory.SaveAsync(profileCandidateId, ProfileData(), CancellationToken.None);
            Assert.Equal("Avenida Reforma", saved.Street);
            Assert.Equal("06000", saved.PostalCode);
            Assert.Equal("5555555555", saved.EmergencyPhone);
        }

        await using (var read = _fixture.CreateContext())
        {
            await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);
            var row = await read.CandidateProfiles.AsNoTracking()
                .SingleAsync(profile => profile.CandidateId == profileCandidateId);

            foreach (var encrypted in new[]
            {
                row.Street,
                row.ExteriorNumber,
                row.Neighborhood,
                row.City,
                row.State,
                row.PostalCode,
                row.EmergencyName,
                row.EmergencyRelationship,
                row.EmergencyPhone,
            })
            {
                Assert.StartsWith("enc:v1:", encrypted, StringComparison.Ordinal);
            }

            Assert.DoesNotContain("Avenida Reforma", row.Street, StringComparison.Ordinal);
            Assert.DoesNotContain("06000", row.PostalCode, StringComparison.Ordinal);
            Assert.DoesNotContain("5555555555", row.EmergencyPhone, StringComparison.Ordinal);
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var directory = ProfileDirectory(db, protector);
            var readBack = await directory.GetAsync(profileCandidateId, CancellationToken.None);
            Assert.Equal("Avenida Reforma", readBack!.Street);
            Assert.Equal("123", readBack.ExteriorNumber);
            Assert.Equal("Centro", readBack.Neighborhood);
            Assert.Equal("06000", readBack.PostalCode);
            Assert.Equal("María López", readBack.EmergencyName);
            Assert.Equal("5555555555", readBack.EmergencyPhone);
        }

        // A profile written before G7 (plain text) remains readable.
        var legacyProfileCandidate = await CandidateAsync(phone: null);
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var sensitive = Sensitive(protector);
            var profile = CandidateProfile.Create(
                _fixture.Login.Id,
                legacyProfileCandidate,
                ProfileData() with { Street = "Calle Legacy" },
                sensitive.Hash(Curp),
                sensitive.Protect(Curp),
                sensitive.Protect("12345678901"),
                _fixture.Clock.UtcNow);
            db.CandidateProfiles.Add(profile);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var directory = ProfileDirectory(db, protector);
            var legacy = await directory.GetAsync(legacyProfileCandidate, CancellationToken.None);
            Assert.Equal("Calle Legacy", legacy!.Street);
            Assert.Equal("06000", legacy.PostalCode);
        }
    }

    private EfCandidateProfileDirectory ProfileDirectory(CanteraDbContext db, ISecretProtector protector)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);

        return new EfCandidateProfileDirectory(
            db,
            tenant,
            Sensitive(protector),
            new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
            _fixture.Clock,
            protector);
    }

    private static SensitiveData Sensitive(ISecretProtector protector) =>
        new(protector, PostgresFixture.SigningKey);

    private async Task<Guid> CandidateAsync(string? phone)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Persona PII {suffix}", $"pii-{suffix}@example.test", phone);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private static CandidateProfileData ProfileData() => new(
        Curp,
        "12345678901",
        new DateOnly(1990, 5, 15),
        "Avenida Reforma",
        "123",
        null,
        "Centro",
        "Ciudad de México",
        "Ciudad de México",
        "06000",
        "María López",
        "Madre",
        "5555555555");

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
