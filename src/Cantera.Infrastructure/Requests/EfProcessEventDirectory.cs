using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Requests;

/// <summary>V2-010. Reads the normalized timeline of one row, oldest first.</summary>
public sealed class EfProcessEventDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IProcessEventDirectory
{
    public async Task<IReadOnlyList<TimelineEntry>> ReadAsync(
        string entity, Guid entityId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A timeline runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var rows = await db.ProcessEvents.AsNoTracking()
            .Where(processEvent => processEvent.Entity == entity && processEvent.EntityId == entityId)
            .OrderBy(processEvent => processEvent.OccurredAt)
            .ThenBy(processEvent => processEvent.Id)
            .ToListAsync(cancellationToken);

        var actorIds = rows
            .Where(row => row.ActorId is not null)
            .Select(row => row.ActorId!.Value)
            .Distinct()
            .ToList();

        var actors = await db.UserAccounts.AsNoTracking()
            .Where(user => actorIds.Contains(user.Id))
            .Select(user => new { user.Id, user.FullName, user.Email })
            .ToDictionaryAsync(user => user.Id, user => user, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows
            .Select(row =>
            {
                var actor = row.ActorId is { } id && actors.TryGetValue(id, out var found) ? found : null;

                return new TimelineEntry(
                    row.Id,
                    row.Entity,
                    row.EntityId,
                    row.OrganizationId,
                    row.Action,
                    row.ActorId,
                    actor?.FullName,
                    actor?.Email,
                    row.ActorRole,
                    row.OccurredAt,
                    row.Data is null ? null : JsonSerializer.Deserialize<JsonElement>(row.Data));
            })
            .ToList();
    }
}
