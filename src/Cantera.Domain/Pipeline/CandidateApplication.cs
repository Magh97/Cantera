using Cantera.Domain.Common;

namespace Cantera.Domain.Pipeline;

/// <summary>An application in the search is either moving or finished.</summary>
public enum ApplicationStatus
{
    Active,
    Closed,
}

/// <summary>What the screening decided, when it has run. Null means it has not run yet.</summary>
public enum ScreeningResult
{
    Passed,
    Failed,
    Unknown,
}

/// <summary>
/// JOB-07 and PIP-01. One person's candidacy for one vacancy. Named <c>CandidateApplication</c>
/// because <c>Application</c> is already the namespace of the use cases. It is the row the pipeline
/// shows and the row every move rewrites: where it stands now, where it stood before, and since
/// when, with the channel it arrived through kept because source effectiveness is measured here.
///
/// A candidate applies once per vacancy — the pair is unique — and an application cannot have the
/// same stage as its previous one, because a move that changes nothing is not a move.
/// </summary>
public sealed class CandidateApplication
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid VacancyId { get; set; }

    public Guid CandidateId { get; set; }

    public Guid CurrentStageId { get; set; }

    public Guid? PreviousStageId { get; set; }

    public DateTimeOffset CurrentSince { get; private set; }

    /// <summary>JOB-07. Never null: every application came from somewhere, or it is not measurable.</summary>
    public Guid SourceChannelId { get; set; }

    public ScreeningResult? ScreeningResult { get; set; }

    /// <summary>SCR-07. A red-flag answer does not change the result; it asks a person to look.</summary>
    public bool NeedsReview { get; set; }

    public ApplicationStatus Status { get; set; } = ApplicationStatus.Active;

    /// <summary>
    /// PIP-02. Records one move: the stage it leaves becomes the previous one, the new stage starts
    /// its clock, and a move to a terminal stage may close the application.
    /// </summary>
    public void MoveTo(Guid stageId, DateTimeOffset at, bool close = false)
    {
        if (stageId == CurrentStageId)
        {
            throw new DomainException(
                ErrorCodes.StageTransitionInvalid, "The application is already in that stage.");
        }

        PreviousStageId = CurrentStageId;
        CurrentStageId = stageId;
        CurrentSince = at;

        if (close)
        {
            Status = ApplicationStatus.Closed;
        }
    }

    /// <summary>
    /// SCR-13. A rejected application comes back to the stage it left and the rejection stays in the
    /// history. Only a closed application is reopened, and never to the stage it is already in.
    /// </summary>
    public void Reopen(Guid stageId, DateTimeOffset at)
    {
        if (Status != ApplicationStatus.Closed)
        {
            throw new DomainException(
                ErrorCodes.StageTransitionInvalid, "Only a closed application can be reopened.");
        }

        if (stageId == CurrentStageId)
        {
            throw new DomainException(
                ErrorCodes.StageTransitionInvalid, "The application is already in that stage.");
        }

        PreviousStageId = CurrentStageId;
        CurrentStageId = stageId;
        CurrentSince = at;
        Status = ApplicationStatus.Active;
    }
}
