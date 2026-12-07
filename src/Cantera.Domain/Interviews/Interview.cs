using Cantera.Domain.Common;

namespace Cantera.Domain.Interviews;

/// <summary>ITV-01. How the interview happens, because the invitation says where to be.</summary>
public enum InterviewMode
{
    InPerson,
    Phone,
    Video,
}

public enum InterviewStatus
{
    Scheduled,
    Completed,
    Cancelled,
    NoShow,
}

/// <summary>V2-059. The outcome of the stage: passed or failed, with the note the evaluator leaves.</summary>
public enum InterviewResult
{
    Passed,
    Failed,
}

/// <summary>
/// ITV-01 and ITV-06. One interview of one application. The panel lives in its own table; the
/// previous slot lives in <see cref="InterviewHistory"/>, so a reschedule leaves a row instead of
/// rewriting the only evidence of when the candidate was expected.
/// </summary>
public sealed class Interview
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>V2-055. The configured stage, or null when the interview used the global catalog.</summary>
    public Guid? StageId { get; set; }

    /// <summary>V2-055. The stage name at scheduling time, kept when the configuration changes.</summary>
    public string? StageName { get; set; }

    public DateTimeOffset ScheduledAt { get; set; }

    public short DurationMin { get; set; } = 45;

    public InterviewMode Mode { get; set; } = InterviewMode.Video;

    public string? Location { get; set; }

    public InterviewStatus Status { get; set; } = InterviewStatus.Scheduled;

    public string? CancelReason { get; set; }

    /// <summary>V2-059. Null while the stage is pending.</summary>
    public InterviewResult? Result { get; set; }

    public string? ResultNote { get; set; }

    public DateTimeOffset? ResultedAt { get; set; }

    public Guid? ResultedBy { get; set; }

    public Guid CreatedBy { get; set; }

    public void Reschedule(DateTimeOffset at, short durationMin, InterviewMode mode, string? location)
    {
        if (Status != InterviewStatus.Scheduled)
        {
            throw new DomainException(ErrorCodes.Conflict, "Only a scheduled interview can be rescheduled.");
        }

        ScheduledAt = at;
        DurationMin = durationMin;
        Mode = mode;
        Location = location;
    }

    public void Cancel(string reason)
    {
        if (Status != InterviewStatus.Scheduled)
        {
            throw new DomainException(ErrorCodes.Conflict, "Only a scheduled interview can be cancelled.");
        }

        Status = InterviewStatus.Cancelled;
        CancelReason = reason;
    }

    /// <summary>V2-059. The evaluator closes the stage with its result and note; it happens once.</summary>
    public void RecordResult(InterviewResult result, string? note, Guid actorId, DateTimeOffset now)
    {
        if (Status != InterviewStatus.Scheduled)
        {
            throw new DomainException(ErrorCodes.Conflict, "This interview already has a result or is not scheduled.");
        }

        Status = InterviewStatus.Completed;
        Result = result;
        ResultNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ResultedAt = now;
        ResultedBy = actorId;
    }
}
