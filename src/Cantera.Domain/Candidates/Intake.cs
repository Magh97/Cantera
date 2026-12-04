using Cantera.Domain.Common;

namespace Cantera.Domain.Candidates;

public enum IntakeStatus
{
    Unrouted,
    Routed,
    Rejected,
    Duplicate,
}

/// <summary>
/// CVS-04 and CVS-08. One receipt of one file: the message it came in, who sent it, what it was
/// called and when it arrived. A duplicate is its own status and not a second row of the same
/// message: the second attachment did arrive, and a queue that hides it cannot explain itself.
///
/// The candidate it becomes is a column without a foreign key until the candidate table exists;
/// the next task in the wave adds it, which is why the column is nullable and nothing reads it yet.
/// </summary>
public sealed class Intake
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    /// <summary>The mailbox identifier. Null for a manual upload, and several nulls are allowed.</summary>
    public string? MessageId { get; set; }

    public string FromAddress { get; set; } = string.Empty;

    public string? Subject { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public Guid FileId { get; set; }

    public IntakeStatus Status { get; set; } = IntakeStatus.Unrouted;

    public string? RejectionReason { get; set; }

    public Guid? VacancyId { get; set; }

    /// <summary>The channel the receipt was routed through; the application inherits it at T-056.</summary>
    public Guid? SourceChannelId { get; set; }

    public Guid? CandidateId { get; set; }

    public void Route(Guid vacancyId, Guid channelId)
    {
        if (Status is IntakeStatus.Routed or IntakeStatus.Rejected)
        {
            throw new DomainException(ErrorCodes.Conflict, "The intake has already been decided.");
        }

        VacancyId = vacancyId;
        SourceChannelId = channelId;
        Status = IntakeStatus.Routed;
    }

    public void Reject(string reason)
    {
        if (Status is IntakeStatus.Routed or IntakeStatus.Rejected)
        {
            throw new DomainException(ErrorCodes.Conflict, "The intake has already been decided.");
        }

        RejectionReason = reason;
        Status = IntakeStatus.Rejected;
    }
}
