using Cantera.Application.Abstractions;
using Cantera.Domain.Common;

namespace Cantera.Application.Notifications;

/// <summary>V2-086. One event and the channels it uses.</summary>
public sealed record NotificationEventView(
    string Key,
    string Label,
    string Group,
    bool InApp,
    bool Email,
    bool Active);

public interface INotificationEventDirectory
{
    Task<IReadOnlyList<NotificationEventView>> ListAsync(CancellationToken cancellationToken);

    Task<NotificationEventView> UpdateAsync(
        string key, bool inApp, bool email, bool active, CancellationToken cancellationToken);
}

public sealed class NotificationEventHandlers(INotificationEventDirectory events)
{
    public Task<IReadOnlyList<NotificationEventView>> ListAsync(CancellationToken cancellationToken) =>
        events.ListAsync(cancellationToken);

    public Task<NotificationEventView> UpdateAsync(
        string? key, bool inApp, bool email, bool active, CancellationToken cancellationToken)
    {
        var normalized = (key ?? string.Empty).Trim();

        if (normalized.Length == 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The event key is required.", field: "key");
        }

        return events.UpdateAsync(normalized, inApp, email, active, cancellationToken);
    }
}
