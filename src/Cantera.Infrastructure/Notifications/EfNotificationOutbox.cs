using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// T-106, NOT-02, NOT-04 and NOT-05. The worker reads the pending rows in one short transaction,
/// then sends each one in its own: a mail server that hangs must not hold a transaction that locks
/// the row, and a failed send updates the same row with the attempt and the detail.
/// </summary>
public sealed class EfNotificationOutbox(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    INotificationTemplateDirectory templates,
    ITenantSettings settings,
    ISmtpMailer mailer,
    INotificationValues values,
    IClock clock) : INotificationOutbox
{
    private const short RetryLimit = 3;
    private const int BatchSize = 50;

    public async Task<int> DispatchAsync(CancellationToken cancellationToken)
    {
        var ids = await PendingIdsAsync(cancellationToken);

        foreach (var id in ids)
        {
            await DispatchOneAsync(id, cancellationToken);
        }

        return ids.Count;
    }

    public async Task<IReadOnlyList<NotificationLogView>> ListAsync(
        string? status, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.NotificationLog.AsNoTracking();

        if (status is not null)
        {
            var wanted = FromWord(status);

            query = query.Where(row => row.Status == wanted);
        }

        var rows = await query
            .OrderByDescending(row => row.CreatedAt)
            .Select(row => new NotificationLogView(
                row.Id,
                row.TemplateKey,
                row.Recipient,
                Word(row.Status),
                row.Attempts,
                row.ErrorDetail,
                row.CreatedAt,
                row.SentAt))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<NotificationLogView> RetryAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.NotificationLog
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The notification does not exist.");

        if (row.Attempts >= RetryLimit)
        {
            throw new DomainException(
                ErrorCodes.RetryLimitReached,
                "The notification already used its three attempts.");
        }

        if (row.Status is NotificationStatus.Sent or NotificationStatus.Skipped)
        {
            throw new DomainException(ErrorCodes.Conflict, "The notification already ended.");
        }

        row.Status = NotificationStatus.Pending;
        row.ErrorDetail = null;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new NotificationLogView(
            row.Id,
            row.TemplateKey,
            row.Recipient,
            Word(row.Status),
            row.Attempts,
            row.ErrorDetail,
            row.CreatedAt,
            row.SentAt);
    }

    private async Task<IReadOnlyList<Guid>> PendingIdsAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var ids = await db.NotificationLog.AsNoTracking()
            .Where(row => row.Status == NotificationStatus.Pending
                || (row.Status == NotificationStatus.Failed && row.Attempts < RetryLimit))
            .OrderBy(row => row.CreatedAt)
            .Take(BatchSize)
            .Select(row => row.Id)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ids;
    }

    private async Task DispatchOneAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.NotificationLog
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (row is null
            || row.Status is NotificationStatus.Sent or NotificationStatus.Skipped
            || (row.Status is NotificationStatus.Failed && row.Attempts >= RetryLimit))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var template = await templates.FindAsync(row.TemplateKey, cancellationToken);

        if (template is null
            && row.TemplateKey.StartsWith(NotificationKeys.ApplicationRejected + ".", StringComparison.Ordinal))
        {
            template = await templates.FindAsync(NotificationKeys.ApplicationRejected, cancellationToken);
        }

        if (template is null)
        {
            row.Status = NotificationStatus.Skipped;
            row.ErrorDetail = $"Template '{row.TemplateKey}' is not active.";
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var smtp = await settings.ReadSmtpAsync(cancellationToken);

        if (smtp is null)
        {
            row.Status = NotificationStatus.Failed;
            row.Attempts = (short)Math.Min(row.Attempts + 1, RetryLimit);
            row.ErrorDetail = "SMTP is not configured.";
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var valuesFor = await values.ResolveAsync(row, cancellationToken);
        var subject = NotificationRenderer.Render(template.Subject, valuesFor);
        var body = NotificationRenderer.Render(template.Body, valuesFor);

        try
        {
            await mailer.SendAsync(smtp, row.Recipient, subject, body, cancellationToken);

            row.Status = NotificationStatus.Sent;
            row.SentAt = clock.UtcNow;
            row.ErrorDetail = null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception failure)
        {
            row.Status = NotificationStatus.Failed;
            row.Attempts = (short)Math.Min(row.Attempts + 1, RetryLimit);
            row.ErrorDetail = failure.Message;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A notification lives inside a tenant; none is bound.");

    private static string Word(NotificationStatus status) => status switch
    {
        NotificationStatus.Pending => "pending",
        NotificationStatus.Sent => "sent",
        NotificationStatus.Failed => "failed",
        _ => "skipped",
    };

    private static NotificationStatus FromWord(string word) => word switch
    {
        "pending" => NotificationStatus.Pending,
        "sent" => NotificationStatus.Sent,
        "failed" => NotificationStatus.Failed,
        _ => NotificationStatus.Skipped,
    };
}
