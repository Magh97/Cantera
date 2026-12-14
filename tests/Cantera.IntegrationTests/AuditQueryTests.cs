using Cantera.Application.Abstractions;
using Cantera.Application.Audit;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-116, AUD-02 and AUD-04. The list is filtered and newest first; the detail is the only view with
/// the before and after snapshots.
/// </summary>
public sealed class AuditQueryTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public AuditQueryTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_query_filters_and_the_detail_carries_the_snapshots()
    {
        var entity = $"test.audit.{Guid.NewGuid():N}"[..24];
        var subject = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await using var db = _fixture.CreateContext();

        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            var writer = new EfAuditWriter(db, new Actor(actorId), tenant);

            await writer.WriteAsync(
                entity, subject, "updated", new { name = "Antes" }, new { name = "Después" }, "motivo uno", CancellationToken.None);

            await writer.WriteAsync(
                entity, subject, "updated", new { name = "Después" }, new { name = "Final" }, "motivo dos", CancellationToken.None);

            await transaction.CommitAsync();
        }

        var directory = new EfAuditDirectory(db, tenant);

        var rows = await directory.QueryAsync(
            new AuditFilter(actorId, entity, subject, null, null, 200), CancellationToken.None);

        Assert.Equal(2, rows.Count);
        Assert.Equal("motivo dos", rows[0].Reason);
        Assert.Equal("motivo uno", rows[1].Reason);

        var detail = await directory.ReadAsync(rows[1].Id, CancellationToken.None);
        Assert.Contains("Antes", detail.Before, StringComparison.Ordinal);
        Assert.Contains("Después", detail.After, StringComparison.Ordinal);
        Assert.Equal("motivo uno", detail.Reason);

        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            directory.ReadAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(ErrorCodes.NotFound, unknown.Code);
    }

    [Fact]
    public async Task An_end_before_the_start_is_refused()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        await using var db = _fixture.CreateContext();

        var handlers = new AuditHandlers(new EfAuditDirectory(db, tenant));

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            handlers.QueryAsync(
                new AuditFilter(null, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(-1), 200),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("from", refusal.Field);
    }

    [Fact]
    public async Task Cursor_pages_past_the_last_id_without_repeating_or_skipping_entries()
    {
        var entity = $"test.audit.cursor.{Guid.NewGuid():N}"[..28];
        var subject = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await using var db = _fixture.CreateContext();

        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            var writer = new EfAuditWriter(db, new Actor(actorId), tenant);

            // Same clock instant: the (occurredAt, id) cursor has to break the tie by id.
            for (var index = 1; index <= 5; index++)
            {
                await writer.WriteAsync(
                    entity, subject, "updated", null, new { index }, $"motivo {index}", CancellationToken.None);
            }

            await transaction.CommitAsync();
        }

        var directory = new EfAuditDirectory(db, tenant);

        var first = await directory.QueryAsync(
            new AuditFilter(actorId, entity, subject, null, null, 2), CancellationToken.None);

        var second = await directory.QueryAsync(
            new AuditFilter(actorId, entity, subject, null, null, 2, Cursor: first[^1].Id),
            CancellationToken.None);

        var third = await directory.QueryAsync(
            new AuditFilter(actorId, entity, subject, null, null, 2, Cursor: second[^1].Id),
            CancellationToken.None);

        var paged = first.Concat(second).Concat(third).Select(entry => entry.Id).ToList();

        Assert.Equal(2, first.Count);
        Assert.Equal(2, second.Count);
        Assert.Single(third);
        Assert.Equal(5, paged.Distinct().Count());
        Assert.DoesNotContain(first[^1].Id, second.Select(entry => entry.Id));

        var all = await directory.QueryAsync(
            new AuditFilter(actorId, entity, subject, null, null, 200), CancellationToken.None);

        Assert.Equal(all.Select(entry => entry.Id), paged);
    }

    [Fact]
    public async Task Cursor_and_skip_together_are_refused()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        await using var db = _fixture.CreateContext();

        var handlers = new AuditHandlers(new EfAuditDirectory(db, tenant));

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            handlers.QueryAsync(
                new AuditFilter(null, null, null, null, null, 20, Skip: 1, Cursor: Guid.NewGuid()),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("cursor", refusal.Field);
    }

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "recruiter";

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
