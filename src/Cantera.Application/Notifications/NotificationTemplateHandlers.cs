using System.Text.RegularExpressions;
using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Notifications;

namespace Cantera.Application.Notifications;

public sealed record NotificationTemplateView(
    Guid Id,
    string Key,
    string Locale,
    string Subject,
    string Body,
    bool Active);

public interface INotificationTemplateDirectory
{
    Task<IReadOnlyList<NotificationTemplateView>> ListAsync(CancellationToken cancellationToken);

    Task<NotificationTemplateView?> FindAsync(string key, CancellationToken cancellationToken);

    Task<NotificationTemplateView> CreateAsync(NotificationTemplate draft, CancellationToken cancellationToken);

    Task<NotificationTemplateView> UpdateAsync(
        Guid id, string? subject, string? body, bool? active, CancellationToken cancellationToken);
}

/// <summary>
/// T-104, NOT-01 and SCR-12. A template is key plus locale plus subject plus body. The key is data
/// the process enqueues, so it is normalized and validated before the write; the rejection lookup
/// tries the stage's key first and the default second.
/// </summary>
public sealed partial class NotificationTemplateHandlers(
    INotificationTemplateDirectory templates,
    ICurrentTenant currentTenant)
{
    [GeneratedRegex(@"^[a-z][a-z0-9_.]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    public Task<IReadOnlyList<NotificationTemplateView>> ListAsync(CancellationToken cancellationToken) =>
        templates.ListAsync(cancellationToken);

    public async Task<NotificationTemplateView?> FindRejectionAsync(
        string stageKey, CancellationToken cancellationToken)
    {
        var specific = await templates.FindAsync(NotificationKeys.RejectionFor(stageKey), cancellationToken);

        return specific ?? await templates.FindAsync(NotificationKeys.ApplicationRejected, cancellationToken);
    }

    public async Task<NotificationTemplateView> CreateAsync(
        string? key,
        string? locale,
        string? subject,
        string? body,
        CancellationToken cancellationToken)
    {
        var normalized = (key ?? string.Empty).Trim().ToLowerInvariant();

        if (normalized.Length is < 3 or > 80 || !KeyPattern().IsMatch(normalized))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The template key is 3 to 80 characters, lowercase letters, digits, dots or underscores.",
                field: "key");
        }

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The template needs a subject.", field: "subject");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The template needs a body.", field: "body");
        }

        var language = string.IsNullOrWhiteSpace(locale) ? NotificationKeys.DefaultLocale : locale.Trim();

        var template = new NotificationTemplate
        {
            TenantId = currentTenant.TenantId
                ?? throw new InvalidOperationException("A template lives inside a tenant; none is bound."),
            Key = normalized,
            Locale = language,
            Subject = subject.Trim(),
            Body = body.Trim(),
        };

        return await templates.CreateAsync(template, cancellationToken);
    }

    public Task<NotificationTemplateView> UpdateAsync(
        Guid id, string? subject, string? body, bool? active, CancellationToken cancellationToken)
    {
        if (subject is not null && string.IsNullOrWhiteSpace(subject))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The subject cannot be empty.", field: "subject");
        }

        if (body is not null && string.IsNullOrWhiteSpace(body))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The body cannot be empty.", field: "body");
        }

        return templates.UpdateAsync(id, subject?.Trim(), body?.Trim(), active, cancellationToken);
    }
}
