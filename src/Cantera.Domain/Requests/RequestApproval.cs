namespace Cantera.Domain.Requests;

public enum ApprovalDecision
{
    Approved,
    Rejected,
}

/// <summary>
/// REQ-05 and REQ-08. One decision, by one actor, at one level of one round. The unique key on
/// (request, round, level) is what makes a second decision at the same level impossible rather
/// than merely unlikely: an approval that can be given twice is not an approval trail.
/// </summary>
public sealed class RequestApproval
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid RequestId { get; set; }

    public short Round { get; set; }

    /// <summary>Level 1 is the direct manager, level 2 is the direction (T-030).</summary>
    public short Level { get; set; }

    public ApprovalDecision Decision { get; set; }

    /// <summary>Required for a rejection and kept for an approval when the actor explains it.</summary>
    public string? Reason { get; set; }

    /// <summary>
    /// V2-044. Null when the level had nobody and the system approved it automatically; every human
    /// decision names its actor.
    /// </summary>
    public Guid? ActorId { get; set; }

    /// <summary>The role the actor held at the moment of the decision, not the one they hold now.</summary>
    public string RoleAtDecision { get; set; } = string.Empty;

    public DateTimeOffset DecidedAt { get; private set; }
}
