using Cantera.Application.Abstractions;
using Cantera.Application.Audit;
using Cantera.Domain.Audit;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Audit;

/// <summary>
/// T-116 and AUD-02/AUD-04. The filters are the fields the screen offers; the list is newest first
/// and the detail carries the two snapshots.
/// </summary>
public sealed class EfAuditDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IAuditDirectory
{
    public async Task<IReadOnlyList<AuditEntryView>> QueryAsync(
        AuditFilter filter, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.AuditLog.AsNoTracking();

        if (filter.ActorId is { } actorId)
        {
            query = query.Where(entry => entry.ActorId == actorId);
        }

        if (filter.Entity is { } entity)
        {
            query = query.Where(entry => entry.Entity == entity);
        }

        if (filter.EntityId is { } entityId)
        {
            query = query.Where(entry => entry.EntityId == entityId);
        }

        if (filter.From is { } from)
        {
            query = query.Where(entry => entry.OccurredAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(entry => entry.OccurredAt <= to);
        }

        if (filter.Cursor is { } cursorId)
        {
            var cursor = await db.AuditLog.AsNoTracking()
                .Where(entry => entry.Id == cursorId)
                .Select(entry => new { entry.OccurredAt, entry.Id })
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.ValidationFailed, "The cursor is not an entry of this log.", "cursor");

            query = query.Where(entry => EF.Functions.LessThan(
                new ValueTuple<DateTimeOffset, Guid>(entry.OccurredAt, entry.Id),
                new ValueTuple<DateTimeOffset, Guid>(cursor.OccurredAt, cursor.Id)));
        }

        var rows = await query
            .OrderByDescending(entry => entry.OccurredAt)
            .ThenByDescending(entry => entry.Id)
            .Skip(filter.Cursor is null ? filter.Skip : 0)
            .Take(filter.Take)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows.Select(View).ToList();
    }

    public async Task<AuditDetailView> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var entry = await db.AuditLog.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The audit entry does not exist.");

        await transaction.CommitAsync(cancellationToken);

        return new AuditDetailView(
            entry.Id,
            entry.ActorId,
            entry.ActorRole,
            entry.Entity,
            entry.EntityId,
            entry.Action,
            entry.Before,
            entry.After,
            entry.Reason,
            entry.Ip?.ToString(),
            entry.CorrelationId,
            entry.OccurredAt);
    }

    private static AuditEntryView View(AuditEntry entry) =>
        new(
            entry.Id,
            entry.ActorId,
            entry.ActorRole,
            entry.Entity,
            entry.EntityId,
            entry.Action,
            entry.Reason,
            entry.CorrelationId,
            entry.OccurredAt);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An audit read runs inside a tenant; none is bound.");
}
