using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Common;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// T-104 and NOT-01. The templates are tenant data: the list is ordered by key and locale, the
/// lookup prefers the default locale, and a duplicate key plus locale is `CONFLICT` before it
/// reaches the reader.
/// </summary>
public sealed class EfNotificationTemplateDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : INotificationTemplateDirectory
{
    public async Task<IReadOnlyList<NotificationTemplateView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.NotificationTemplates.AsNoTracking()
            .OrderBy(template => template.Key)
            .ThenBy(template => template.Locale)
            .Select(template => new NotificationTemplateView(
                template.Id,
                template.Key,
                template.Locale,
                template.Subject,
                template.Body,
                template.Active))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<NotificationTemplateView?> FindAsync(string key, CancellationToken cancellationToken)
    {
        // The outbox calls this inside its own tenant transaction; starting a second one on the
        // same connection is invalid. If a transaction is already open, the tenant is bound.
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.BeginTenantTransactionAsync(TenantId(), cancellationToken)
            : null;

        var template = await db.NotificationTemplates.AsNoTracking()
            .Where(candidate => candidate.Key == key && candidate.Active)
            .OrderBy(candidate => candidate.Locale == NotificationKeys.DefaultLocale ? 0 : 1)
            .ThenBy(candidate => candidate.Locale)
            .FirstOrDefaultAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return template is null ? null : View(template);
    }

    public async Task<NotificationTemplateView> CreateAsync(
        NotificationTemplate draft, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        db.NotificationTemplates.Add(draft);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure)
            when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.Conflict, "A template with that key and locale already exists.");
        }

        await transaction.CommitAsync(cancellationToken);
        return View(draft);
    }

    public async Task<NotificationTemplateView> UpdateAsync(
        Guid id, string? subject, string? body, bool? active, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var template = await db.NotificationTemplates
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The template does not exist.");

        if (subject is not null)
        {
            template.Subject = subject;
        }

        if (body is not null)
        {
            template.Body = body;
        }

        if (active is { } value)
        {
            template.Active = value;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return View(template);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A template lives inside a tenant; none is bound.");

    private static NotificationTemplateView View(NotificationTemplate template) =>
        new(template.Id, template.Key, template.Locale, template.Subject, template.Body, template.Active);
}
