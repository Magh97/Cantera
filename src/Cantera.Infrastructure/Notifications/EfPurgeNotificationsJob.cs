using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// V2-088. The retention window comes from `Notifications:RetentionDays`, 180 by default. The pass
/// removes the read notices and the delivered mails past the window and leaves the pending ones.
/// </summary>
public sealed class EfPurgeNotificationsJob(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IConfiguration configuration,
    IClock clock) : IPurgeNotificationsJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var days = int.TryParse(configuration["Notifications:RetentionDays"], out var configured)
            ? configured
            : 180;

        if (days <= 0)
        {
            return 0;
        }

        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("The retention pass runs inside a tenant; none is bound.");

        var cutoff = clock.UtcNow.AddDays(-days);

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var notices = await db.InAppNotifications
            .Where(row => row.ReadAt != null && row.ReadAt < cutoff)
            .ToListAsync(cancellationToken);

        var mails = await db.NotificationLog
            .Where(row => row.Status != NotificationStatus.Pending && row.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);

        db.InAppNotifications.RemoveRange(notices);
        db.NotificationLog.RemoveRange(mails);

        var removed = notices.Count + mails.Count;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return removed;
    }
}
