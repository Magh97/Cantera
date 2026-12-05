using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Intakes;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-107 and CAN-07. Receipt queues its notice inside the intake transaction; a blocked candidate
/// never gets a row, because the check happens before the row exists and not in the worker.
/// </summary>
public sealed class NotificationTriggerTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public NotificationTriggerTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_uploaded_intake_queues_its_receipt()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        var email = $"receipt-{Guid.NewGuid():N}@example.test";

        await using (var db = _fixture.CreateContext())
        {
            var directory = new EfIntakeDirectory(db, tenant, new EfNotifier(db, tenant));
            var hash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

            await directory.RecordAsync(
                new StoredBlob($"test/{hash[..2]}/{hash}", hash, 128, "application/pdf", "cv.pdf"),
                email,
                "Mi CV",
                _fixture.Clock.UtcNow,
                null,
                $"message-{Guid.NewGuid():N}",
                CancellationToken.None);
        }

        await using (var db = _fixture.CreateContext())
        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            var queued = await db.NotificationLog.AsNoTracking()
                .Where(row => row.Recipient == email && row.TemplateKey == NotificationKeys.IntakeReceived)
                .ToListAsync();

            Assert.Single(queued);
            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task A_blocked_candidate_is_not_queued()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        var email = $"blocked-{Guid.NewGuid():N}@example.test";
        var key = $"test.blocked.{Guid.NewGuid():N}"[..24];
        Guid candidateId;

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
            candidate.Register("Persona Bloqueada", email, phone: null);
            candidate.Blocked = true;
            db.Candidates.Add(candidate);
            candidateId = candidate.Id;

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            await new EfNotifier(db, tenant).QueueAsync(
                [new RequestNotification(key, email, candidateId)],
                CancellationToken.None);

            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            var queued = await db.NotificationLog.AsNoTracking()
                .Where(row => row.Recipient == email && row.TemplateKey == key)
                .ToListAsync();

            Assert.Empty(queued);
            await transaction.CommitAsync();
        }
    }
}
