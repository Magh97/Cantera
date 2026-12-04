using System.Text.Json.Nodes;
using Cantera.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-050 and CAN-02, CAN-04, CAN-08. The criterion has two refusals and one permission: the same
/// email twice is refused while the first record is alive, a second acceptance of the same notice
/// version is refused, and erasing a record frees the address it used.
/// </summary>
public sealed class CandidatePersistenceTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public CandidatePersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_same_email_twice_is_refused_while_the_first_lives()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Candidates.Add(Person("ana@example.test"));
        await db.SaveChangesAsync();

        db.Candidates.Add(Person("ana@example.test"));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task The_address_is_normalised_before_the_rule_sees_it()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Candidates.Add(Person("  Ana@Example.TEST  "));
        await db.SaveChangesAsync();

        // Same address, different case and spaces: normalisation makes the rule catch it.
        db.Candidates.Add(Person("ANA@example.test"));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task Two_acceptances_of_one_notice_version_are_one_consent()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var candidate = Person("beto@example.test");
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        db.CandidateConsents.Add(Consent(candidate, "2026-01"));
        await db.SaveChangesAsync();

        db.CandidateConsents.Add(Consent(candidate, "2026-01"));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task Erasing_a_candidate_frees_the_address_for_a_new_record()
    {
        const string address = "carla@example.test";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var erased = Person(address);
        db.Candidates.Add(erased);
        await db.SaveChangesAsync();

        erased.Anonymize(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        // The synthetic replacement is unique by construction, and the real address no longer
        // belongs to a living row, so a new candidate can own it.
        db.Candidates.Add(Person(address));
        Assert.Equal(1, await db.SaveChangesAsync());
        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var rows = await read.Candidates.AsNoTracking()
            .Where(candidate => candidate.TenantId == _fixture.Acme.Id && candidate.Email == address)
            .ToListAsync();

        var forgotten = await read.Candidates.AsNoTracking().SingleAsync(candidate => candidate.Id == erased.Id);

        Assert.Single(rows);
        Assert.NotNull(forgotten.AnonymizedAt);
        Assert.Equal(erased.AnonymousEmail, forgotten.Email);
        Assert.Equal("Candidato anonimizado", forgotten.FullName);

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task An_event_payload_round_trips_through_jsonb()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var candidate = Person("dani@example.test");
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = _fixture.Acme.Id,
            CandidateId = candidate.Id,
            Kind = "created",
            Payload = new JsonObject
            {
                ["channel"] = "linkedin",
                ["applications"] = 2,
            },
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var entry = await read.CandidateEvents.AsNoTracking().SingleAsync(e => e.CandidateId == candidate.Id);

        Assert.Equal("created", entry.Kind);
        Assert.Equal("linkedin", entry.Payload["channel"]!.GetValue<string>());
        Assert.Equal(2, entry.Payload["applications"]!.GetValue<int>());
        Assert.Null(entry.ActorId);

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task An_intake_cannot_point_at_a_candidate_that_does_not_exist()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var file = new StoredFile
        {
            TenantId = _fixture.Acme.Id,
            StorageKey = $"acme/intake/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 240_000,
            Mime = "application/pdf",
            OriginalName = "cv.pdf",
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        db.Intakes.Add(new Intake
        {
            TenantId = _fixture.Acme.Id,
            MessageId = "m-orphan",
            FromAddress = "elena@example.test",
            ReceivedAt = DateTimeOffset.UtcNow,
            FileId = file.Id,
            CandidateId = Guid.CreateVersion7(),
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    private Candidate Person(string email)
    {
        var candidate = new Candidate
        {
            TenantId = _fixture.Acme.Id,
            LastActivityAt = DateTimeOffset.UtcNow,
        };

        candidate.Register("Persona de prueba", email, phone: null);
        return candidate;
    }

    private CandidateConsent Consent(Candidate candidate, string version) => new()
    {
        TenantId = _fixture.Acme.Id,
        CandidateId = candidate.Id,
        NoticeVersion = version,
        AcceptedAt = DateTimeOffset.UtcNow,
        Evidence = "Aceptó en línea desde la cola de recepciones.",
    };
}
