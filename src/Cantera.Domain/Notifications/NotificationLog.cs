namespace Cantera.Domain.Notifications;

public enum NotificationStatus
{
    Pending,
    Sent,
    Failed,
    Skipped,
}

/// <summary>
/// The outbox. A notification is a row written inside the transaction that caused it and sent
/// afterwards by the worker, so a mail server that is down cannot roll back an approval and an
/// approval that rolled back cannot leave a mail saying it happened (NFR-3.4).
/// </summary>
public sealed class NotificationLog
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    /// <summary>The template the worker renders: <c>request.submitted</c>, <c>request.approved</c>.</summary>
    public string TemplateKey { get; set; } = string.Empty;

    public string Recipient { get; set; } = string.Empty;

    /// <summary>What the message is about, so the detail can link to it.</summary>
    public Guid? SubjectRef { get; set; }

    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;

    public short Attempts { get; set; }

    public string? ErrorDetail { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? SentAt { get; set; }
}
