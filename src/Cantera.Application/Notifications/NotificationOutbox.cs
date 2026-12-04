using Cantera.Domain.Common;
using Cantera.Domain.Notifications;

namespace Cantera.Application.Notifications;

/// <summary>NOT-04. One row of the delivery log, in the order the screen reads it.</summary>
public sealed record NotificationLogView(
    Guid Id,
    string TemplateKey,
    string Recipient,
    string Status,
    short Attempts,
    string? ErrorDetail,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt);

/// <summary>
/// NOT-02, NOT-04 and NOT-05. The worker's side of the outbox: send what is pending, record the
/// attempt, and let an administrator look at the log or ask for one more try.
/// </summary>
public interface INotificationOutbox
{
    Task<int> DispatchAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<NotificationLogView>> ListAsync(string? status, CancellationToken cancellationToken);

    Task<NotificationLogView> RetryAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// The values a template renders. The row carries a key and a subject reference; the resolver turns
/// that into the candidate, the position, the dates and the reason the template names.
/// </summary>
public interface INotificationValues
{
    Task<IReadOnlyDictionary<string, string>> ResolveAsync(
        NotificationLog row, CancellationToken cancellationToken);
}

/// <summary>
/// T-106, NOT-04 and NOT-05. The log is filtered by the four statuses; the retry refuses a row that
/// already used its three attempts and reopens the same row instead of writing a second one.
/// </summary>
public sealed class NotificationQueueHandlers(INotificationOutbox outbox)
{
    private static readonly string[] Statuses = ["pending", "sent", "failed", "skipped"];

    public Task<IReadOnlyList<NotificationLogView>> ListAsync(
        string? status, CancellationToken cancellationToken)
    {
        var normalized = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();

        if (normalized is not null && !Statuses.Contains(normalized, StringComparer.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status is pending, sent, failed or skipped.",
                field: "status");
        }

        return outbox.ListAsync(normalized, cancellationToken);
    }

    public Task<NotificationLogView> RetryAsync(Guid id, CancellationToken cancellationToken) =>
        outbox.RetryAsync(id, cancellationToken);
}
