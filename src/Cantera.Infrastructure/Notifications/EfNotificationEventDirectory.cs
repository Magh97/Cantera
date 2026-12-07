using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Common;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// V2-086. The tenant's event catalogue. The fixed events are always offered with their default
/// channels; a tenant row overrides them, so an installation that never ran the seed still shows
/// the catalogue and can edit it.
/// </summary>
public sealed class EfNotificationEventDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock) : INotificationEventDirectory
{
    public async Task<IReadOnlyList<NotificationEventView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.NotificationEvents.AsNoTracking().ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var byKey = rows.ToDictionary(row => row.Key, StringComparer.Ordinal);

        var fixedEvents = NotificationEventCatalog.FixedEvents
            .Select(candidate => byKey.TryGetValue(candidate.Key, out var row)
                ? View(row)
                : new NotificationEventView(candidate.Key, candidate.Label, candidate.Group, candidate.InApp, candidate.Email, true))
            .ToList();

        var extras = rows
            .Where(row => NotificationEventCatalog.FixedEvents.All(candidate => candidate.Key != row.Key))
            .Select(View);

        return fixedEvents.Concat(extras)
            .OrderBy(view => view.Group)
            .ThenBy(view => view.Label)
            .ToList();
    }

    public async Task<NotificationEventView> UpdateAsync(
        string key, bool inApp, bool email, bool active, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.NotificationEvents
            .SingleOrDefaultAsync(candidate => candidate.Key == key, cancellationToken);

        if (row is null)
        {
            var definition = NotificationEventCatalog.FixedEvents
                .FirstOrDefault(candidate => candidate.Key == key);

            if (definition.Key is null)
            {
                throw new DomainException(ErrorCodes.NotFound, "The event does not exist.");
            }

            row = new NotificationEvent
            {
                TenantId = TenantId(),
                Key = definition.Key,
                Label = definition.Label,
                GroupName = definition.Group,
            };

            db.NotificationEvents.Add(row);
        }

        row.InApp = inApp;
        row.Email = email;
        row.Active = active;
        row.UpdatedAt = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return View(row);
    }

    private static NotificationEventView View(NotificationEvent row) => new(
        row.Key, row.Label, row.GroupName, row.InApp, row.Email, row.Active);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The event catalogue lives inside a tenant; none is bound.");
}
