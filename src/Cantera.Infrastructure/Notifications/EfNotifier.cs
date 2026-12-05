using Cantera.Application.Abstractions;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// Writes the outbox rows into the transaction the caller already opened. There is no send and no
/// commit here on purpose: the worker reads <c>pending</c> rows and is the only thing that talks to
/// a mail server. A blocked candidate never receives one: the row is not written, so the worker has
/// nothing to skip.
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

        foreach (var notification in notifications.Where(candidate => !string.IsNullOrWhiteSpace(candidate.Recipient)))
        {
            if (blockedSet.Contains(notification.Recipient.Trim()))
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
