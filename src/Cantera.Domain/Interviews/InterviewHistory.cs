namespace Cantera.Domain.Interviews;

public enum InterviewChange
{
    Rescheduled,
    Cancelled,
}

/// <summary>
/// ITV-06. The slot an interview had before it moved or ended. The current row says where it is now;
/// this row says where it was, and why it moved.
/// </summary>
public sealed class InterviewHistory
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid InterviewId { get; set; }

    public InterviewChange Action { get; set; }

    public DateTimeOffset? PreviousScheduledAt { get; set; }

    public short? PreviousDurationMin { get; set; }

    public InterviewMode? PreviousMode { get; set; }

    public string? PreviousLocation { get; set; }

    public string? Reason { get; set; }

    public Guid ChangedBy { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}
