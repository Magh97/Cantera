using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// V2-084. The recipient's own centre. A notice is read by its owner only; the list is newest first
/// and the unread count answers the rail badge without reading the rows.
/// </summary>
public sealed class EfInAppNotificationDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock) : IInAppNotificationDirectory
{
    public async Task<InAppInboxView> ListAsync(
        Guid userId, bool unreadOnly, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.InAppNotifications.AsNoTracking().Where(row => row.UserId == userId);

        var unread = await query.CountAsync(row => row.ReadAt == null, cancellationToken);

        var rows = await (unreadOnly ? query.Where(row => row.ReadAt == null) : query)
            .OrderByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new InAppInboxView(
            unread,
            rows.Select(row => new InAppNotificationView(
                row.Id,
                row.TemplateKey,
                InAppNotificationHandlers.Label(row.TemplateKey),
                InAppNotificationHandlers.Group(row.TemplateKey),
                InAppNotificationHandlers.Link(row.TemplateKey, row.SubjectRef),
                row.CreatedAt,
                row.ReadAt)).ToList());
    }

    public async Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var unread = await db.InAppNotifications.AsNoTracking()
            .CountAsync(row => row.UserId == userId && row.ReadAt == null, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return unread;
    }

    public async Task<InAppNotificationView> MarkReadAsync(
        Guid id, Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.InAppNotifications
            .SingleOrDefaultAsync(notice => notice.Id == id && notice.UserId == userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The notice does not exist.");

        row.Read(clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new InAppNotificationView(
            row.Id,
            row.TemplateKey,
            InAppNotificationHandlers.Label(row.TemplateKey),
            InAppNotificationHandlers.Group(row.TemplateKey),
            InAppNotificationHandlers.Link(row.TemplateKey, row.SubjectRef),
            row.CreatedAt,
            row.ReadAt);
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var unread = await db.InAppNotifications
            .Where(row => row.UserId == userId && row.ReadAt == null)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;

        foreach (var row in unread)
        {
            row.Read(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return unread.Count;
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The notice centre lives inside a tenant; none is bound.");
}
