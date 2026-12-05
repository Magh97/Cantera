using Cantera.Application.Intakes;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Intakes;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-059 and CVS-07. The queue lists receipts without a candidate, oldest first, shows the duplicate
/// badge, leaves a rejected receipt out, and forgets a receipt once it has become a candidate.
/// </summary>
public sealed class IntakeQueueTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public IntakeQueueTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_queue_is_unreconciled_receipts_oldest_first_and_empty_after_the_candidate()
    {
        var content = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var from = $"cola-{Guid.NewGuid():N}@example.test";
        var older = new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);
        var newer = older.AddMinutes(5);

        Guid unroutedId;
        Guid duplicateId;
        Guid rejectedId;

        await using (var db = _fixture.CreateContext())
        {
            var directory = Directory(db);

            var first = await directory.RecordAsync(
                new StoredBlob($"acme/{content}", content, 2048, "application/pdf", "cv.pdf"),
                from, "Mi CV", older, null, "m-1", CancellationToken.None);

            var second = await directory.RecordAsync(
                new StoredBlob($"acme/{content}", content, 2048, "application/pdf", "cv.pdf"),
                from, "Mi CV otra vez", newer, null, "m-2", CancellationToken.None);

            var rejected = await directory.RecordAsync(
                new StoredBlob($"acme/{Guid.NewGuid():N}", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), 2048, "application/pdf", "cv.pdf"),
                from, "Sin CV", older, null, "m-3", CancellationToken.None);

            await directory.RejectAsync(rejected.Id, "No trae CV.", CancellationToken.None);

            unroutedId = first.Id;
            duplicateId = second.Id;
            rejectedId = rejected.Id;
        }

        await using (var db = _fixture.CreateContext())
        {
            var queue = await Directory(db).ListQueueAsync(CancellationToken.None);

            var mine = queue.Where(item => item.Id == unroutedId || item.Id == duplicateId).Select(item => item.Id).ToList();
            Assert.Equal([unroutedId, duplicateId], mine);

            var first = queue.Single(item => item.Id == unroutedId);
            Assert.Equal("unrouted", first.Status);
            Assert.Equal(from, first.FromAddress);
            Assert.Equal("Mi CV", first.Subject);
            Assert.Equal("cv.pdf", first.FileName);
            Assert.Equal(2048, first.SizeBytes);

            var duplicate = queue.Single(item => item.Id == duplicateId);
            Assert.Equal("duplicate", duplicate.Status);
            Assert.DoesNotContain(queue, item => item.Id == rejectedId);
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
            candidate.Register("Persona Reconciliada", $"{from}", phone: null);
            db.Candidates.Add(candidate);
            await db.SaveChangesAsync();

            var duplicate = await db.Intakes.SingleAsync(intake => intake.Id == duplicateId);
            duplicate.CandidateId = candidate.Id;
            await db.SaveChangesAsync();

            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var queue = await Directory(db).ListQueueAsync(CancellationToken.None);
            Assert.Contains(queue, item => item.Id == unroutedId);
            Assert.DoesNotContain(queue, item => item.Id == duplicateId);
        }
    }

    private EfIntakeDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfIntakeDirectory(db, tenant, new EfNotifier(db, tenant));
    }
}
