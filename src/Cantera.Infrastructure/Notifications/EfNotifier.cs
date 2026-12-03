using Cantera.Application.Abstractions;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// Writes the outbox rows into the transaction the caller already opened. There is no send and no
/// commit here on purpose: the worker reads <c>pending</c> rows and is the only thing that talks to
/// a mail server.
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

        foreach (var notification in notifications.Where(candidate => !string.IsNullOrWhiteSpace(candidate.Recipient)))
        {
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
