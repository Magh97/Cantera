using Cantera.Domain.Common;

namespace Cantera.Domain.Notifications;

/// <summary>
/// V2-083. One notice in the recipient's own centre. The row keeps the template key and the subject
/// it points at, so the reader renders the same words the email would and the link stays valid.
/// </summary>
public sealed class InAppNotification
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    public string TemplateKey { get; set; } = string.Empty;

    public Guid? SubjectRef { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }

    public void Read(DateTimeOffset now)
    {
        if (ReadAt is not null)
        {
            throw new DomainException(ErrorCodes.Conflict, "The notice is already read.", field: "status");
        }

        ReadAt = now;
    }
}

/// <summary>
/// V2-086. One event of the catalogue and the channels it uses. A missing row means both channels,
/// so a new event reaches its recipient without a migration that forgets it.
/// </summary>
public sealed class NotificationEvent
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string GroupName { get; set; } = string.Empty;

    public bool InApp { get; set; } = true;

    public bool Email { get; set; } = true;

    public bool Active { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; }
}
