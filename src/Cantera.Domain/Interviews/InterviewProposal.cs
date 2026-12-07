namespace Cantera.Domain.Interviews;

public enum InterviewProposalStatus
{
    Pending,
    Accepted,
    Rejected,
    Superseded,
}

/// <summary>
/// V2-057. One date offered for an interview. One pending proposal per interview: accepting moves
/// the interview to the offered instant, rejecting keeps the current one, and reproposing supersedes
/// the previous pending row instead of erasing it.
/// </summary>
public sealed class InterviewProposal
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid InterviewId { get; set; }

    /// <summary>The instant offered for the interview.</summary>
    public DateTimeOffset ScheduledAt { get; set; }

    public InterviewProposalStatus Status { get; set; } = InterviewProposalStatus.Pending;

    public string? Reason { get; set; }

    public Guid ProposedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? RespondedBy { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }
}

public static class InterviewProposalWords
{
    public static string Status(InterviewProposalStatus status) => status switch
    {
        InterviewProposalStatus.Accepted => "accepted",
        InterviewProposalStatus.Rejected => "rejected",
        InterviewProposalStatus.Superseded => "superseded",
        _ => "pending",
    };

    public static InterviewProposalStatus Status(string value) => value switch
    {
        "accepted" => InterviewProposalStatus.Accepted,
        "rejected" => InterviewProposalStatus.Rejected,
        "superseded" => InterviewProposalStatus.Superseded,
        _ => InterviewProposalStatus.Pending,
    };
}
