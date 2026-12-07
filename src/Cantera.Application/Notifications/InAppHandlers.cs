namespace Cantera.Application.Notifications;

/// <summary>V2-084. One notice in the centre, with the words and the link the reader needs.</summary>
public sealed record InAppNotificationView(
    Guid Id,
    string Key,
    string Label,
    string Group,
    string? Link,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record InAppInboxView(int Unread, IReadOnlyList<InAppNotificationView> Items);

public interface IInAppNotificationDirectory
{
    Task<InAppInboxView> ListAsync(
        Guid userId, bool unreadOnly, CancellationToken cancellationToken);

    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);

    Task<InAppNotificationView> MarkReadAsync(
        Guid id, Guid userId, CancellationToken cancellationToken);

    Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// V2-084 and V2-087. The centre renders the event label and a link to the page that owns it. A
/// notice whose subject has no screen stays readable without a link rather than pointing nowhere.
/// </summary>
public sealed class InAppNotificationHandlers(IInAppNotificationDirectory notices)
{
    public Task<InAppInboxView> ListAsync(Guid userId, bool unreadOnly, CancellationToken cancellationToken) =>
        notices.ListAsync(userId, unreadOnly, cancellationToken);

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        notices.CountUnreadAsync(userId, cancellationToken);

    public Task<InAppNotificationView> MarkReadAsync(
        Guid id, Guid userId, CancellationToken cancellationToken) =>
        notices.MarkReadAsync(id, userId, cancellationToken);

    public Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken) =>
        notices.MarkAllReadAsync(userId, cancellationToken);

    public static string Label(string key) =>
        NotificationEventCatalog.FixedEvents.FirstOrDefault(row => row.Key == key).Label ?? key;

    public static string Group(string key) =>
        NotificationEventCatalog.FixedEvents.FirstOrDefault(row => row.Key == key).Group ?? "Otros";

    /// <summary>The page that owns the event, derived from its key and subject.</summary>
    public static string? Link(string key, Guid? subject)
    {
        if (subject is not { } id)
        {
            return null;
        }

        return key switch
        {
            var value when value.StartsWith("request.", StringComparison.Ordinal) ||
                value.StartsWith("termination.", StringComparison.Ordinal) => $"/solicitudes/{id}",
            var value when value.StartsWith("interview.", StringComparison.Ordinal) => "/entrevistas",
            _ => null,
        };
    }
}
