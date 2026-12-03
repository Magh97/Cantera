using Cantera.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-049 and CVS-03. The criterion has two halves and this file proves both: the same content twice
/// is one stored file and two receipts — the second marked duplicate — and the same mailbox message
/// cannot be recorded twice.
/// </summary>
public sealed class IntakePersistenceTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public IntakePersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_same_content_twice_is_one_file_and_two_receipts_one_duplicate()
    {
        var file = File();

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.StoredFiles.Add(file);

            db.Intakes.Add(Receipt(file, "m-1", IntakeStatus.Unrouted));
            await db.SaveChangesAsync();

            db.Intakes.Add(Receipt(file, "m-2", IntakeStatus.Duplicate));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var files = await read.StoredFiles.AsNoTracking().CountAsync(candidate => candidate.Sha256 == file.Sha256);
        var receipts = await read.Intakes
            .AsNoTracking()
            .Where(intake => intake.FileId == file.Id)
            .OrderBy(intake => intake.MessageId)
            .ToListAsync();

        Assert.Equal(1, files);
        Assert.Equal(2, receipts.Count);
        Assert.Equal(IntakeStatus.Duplicate, receipts[1].Status);
        Assert.Equal(file.Sha256, (await read.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == receipts[1].FileId)).Sha256);

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task The_same_content_cannot_be_stored_twice()
    {
        var file = File();

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        db.StoredFiles.Add(File(file.Sha256));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task The_same_mailbox_message_cannot_be_recorded_twice()
    {
        var file = File();

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        db.Intakes.Add(Receipt(file, "same-message", IntakeStatus.Unrouted));
        await db.SaveChangesAsync();

        db.Intakes.Add(Receipt(file, "same-message", IntakeStatus.Duplicate));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task Two_manual_uploads_have_no_message_and_both_belong_in_the_queue()
    {
        var file = File();

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        // A manual upload arrives with no message identifier; Postgres leaves nulls out of the
        // unique index, so an installer can upload as many as they want.
        db.Intakes.Add(Receipt(file, null, IntakeStatus.Unrouted));
        db.Intakes.Add(Receipt(file, null, IntakeStatus.Unrouted));

        Assert.Equal(2, await db.SaveChangesAsync());
        await transaction.CommitAsync();
    }

    private StoredFile File(string? sha256 = null) => new()
    {
        TenantId = _fixture.Acme.Id,
        StorageKey = $"acme/intake/{Guid.NewGuid():N}",
        Sha256 = sha256 ?? Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
        SizeBytes = 240_000,
        Mime = "application/pdf",
        OriginalName = "cv.pdf",
    };

    private Intake Receipt(StoredFile file, string? messageId, IntakeStatus status) => new()
    {
        TenantId = _fixture.Acme.Id,
        MessageId = messageId,
        FromAddress = "candidato@example.test",
        Subject = "Mi CV",
        ReceivedAt = DateTimeOffset.UtcNow,
        FileId = file.Id,
        Status = status,
    };
}
