using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// V2-083. Writes the outbox rows and the in-app copies into the transaction the caller already
/// opened. The event catalogue decides the channels: an event turned off for email does not leave a
/// mail row, and an internal recipient gets its row in the centre. A blocked candidate never
/// receives one, so the worker has nothing to skip.
/// </summary>
public sealed class EfNotifier(CanteraDbContext db, ICurrentTenant currentTenant) : INotifier
{
    public async Task QueueAsync(IReadOnlyList<RequestNotification> notifications, CancellationToken cancellationToken)
    {
        if (notifications.Count == 0)
        {
            return;
        }

        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A notification belongs to a tenant; none is bound.");

        var recipients = notifications
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate.Recipient))
            .Select(candidate => candidate.Recipient.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var blocked = await db.Candidates.AsNoTracking()
            .Where(candidate => candidate.Blocked && recipients.Contains(candidate.Email))
            .Select(candidate => candidate.Email)
            .ToListAsync(cancellationToken);

        var blockedSet = new HashSet<string>(blocked, StringComparer.OrdinalIgnoreCase);

        var keys = notifications.Select(row => row.TemplateKey).Distinct().ToList();

        var events = await db.NotificationEvents.AsNoTracking()
            .Where(row => keys.Contains(row.Key))
            .ToDictionaryAsync(row => row.Key, cancellationToken);

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => recipients.Contains(user.Email))
            .ToDictionaryAsync(user => user.Email.ToLowerInvariant(), user => user.Id, cancellationToken);

        foreach (var notification in notifications.Where(candidate => !string.IsNullOrWhiteSpace(candidate.Recipient)))
        {
            var email = notification.Recipient.Trim();

            if (blockedSet.Contains(email))
            {
                continue;
            }

            var setting = events.GetValueOrDefault(notification.TemplateKey);

            if (setting is { Active: false })
            {
                continue;
            }

            var inApp = setting?.InApp ?? NotificationEventCatalog.InAppByDefault(notification.TemplateKey);
            var byMail = setting?.Email ?? NotificationEventCatalog.EmailByDefault(notification.TemplateKey);

            if (inApp && users.TryGetValue(email.ToLowerInvariant(), out var userId))
            {
                db.InAppNotifications.Add(new InAppNotification
                {
                    TenantId = tenantId,
                    UserId = userId,
                    TemplateKey = notification.TemplateKey,
                    SubjectRef = notification.SubjectRef,
                });
            }

            if (!byMail)
            {
                continue;
            }

            db.NotificationLog.Add(new NotificationLog
            {
                TenantId = tenantId,
                TemplateKey = notification.TemplateKey,
                Recipient = notification.Recipient,
                SubjectRef = notification.SubjectRef,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
