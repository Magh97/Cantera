using Cantera.Domain.Common;

namespace Cantera.Domain.Requests;

/// <summary>
/// REQ-01 to REQ-03 and ORG-10 as rules instead of hopes. A request is not a note: it carries the
/// money, the reason and the chair, and it is born in <c>draft</c> so nothing can be approved
/// before somebody has finished writing it.
///
/// The justification has a floor of forty characters because "necesitamos gente" is not a reason
/// a direction can approve, and the floor is here rather than in the screen so an import or a
/// script meets the same rule.
/// </summary>
public sealed partial class HeadcountRequest
{
    public const int MinimumJustificationLength = 40;

    public const int MinimumRejectionReasonLength = 10;

    public const short MaximumHeadcount = 50;

    public void Capture(
        short headcount,
        string? justification,
        decimal budgetMonthly,
        string? fundingSource,
        DateOnly? targetStartDate)
    {
        if (headcount is < 1 or > MaximumHeadcount)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"A request asks for between 1 and {MaximumHeadcount} people.",
                field: "headcount");
        }

        var reason = (justification ?? string.Empty).Trim();
        if (reason.Length < MinimumJustificationLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The justification needs at least {MinimumJustificationLength} characters.",
                field: "justification");
        }

        if (budgetMonthly <= 0m)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The monthly budget must be positive.",
                field: "budgetMonthly");
        }

        if (string.IsNullOrWhiteSpace(fundingSource))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The funding source is required.",
                field: "fundingSource");
        }

        Headcount = headcount;
        Justification = reason;
        BudgetMonthly = budgetMonthly;
        FundingSource = fundingSource.Trim();
        TargetStartDate = targetStartDate;
    }

    /// <summary>A new position replaces nobody, so the column stays empty and the schema agrees.</summary>
    public void PlanAsNew()
    {
        Kind = RequestKind.New;
        ReplacesEmployeeId = null;
    }

    /// <summary>
    /// ORG-10. A replacement without the person who left is not a replacement, which is why the
    /// refusal is its own code and not a generic validation failure.
    /// </summary>
    public void PlanAsReplacement(Guid? employeeId)
    {
        if (employeeId is not { } id || id == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ReplacementEmployeeRequired,
                "A replacement names the employee who left.",
                field: "replacesEmployeeId");
        }

        Kind = RequestKind.Replacement;
        ReplacesEmployeeId = id;
    }

    /// <summary>
    /// V2-042. A temporary request carries its own window: the first day is the target start and
    /// the last is the temporary end, and the end must be after the start.
    /// </summary>
    public void PlanAsTemporary(DateOnly? start, DateOnly? end)
    {
        if (start is not { } first)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A temporary request names its first day.",
                field: "targetStartDate");
        }

        if (end is not { } last)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A temporary request names its last day.",
                field: "temporaryEndDate");
        }

        if (last <= first)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The last day of a temporary request must be after its first day.",
                field: "temporaryEndDate");
        }

        Kind = RequestKind.Temporary;
        TargetStartDate = first;
        TemporaryEndDate = last;
        ReplacesEmployeeId = null;
        ExtendsRequestId = null;
        TerminatesEmployeeId = null;
        TerminationDate = null;
        TerminationKind = null;
    }

    /// <summary>
    /// V2-042. An extension prolongs an approved temporary request and must end after it. The new
    /// period starts the day after the extended one, so the request states both dates.
    /// </summary>
    public void PlanAsExtension(
        Guid? extendsRequestId,
        bool extendsApprovedTemporary,
        DateOnly? extendedEnd,
        DateOnly? newEnd)
    {
        if (extendsRequestId is not { } id || id == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "An extension names the temporary request it prolongs.",
                field: "extendsRequestId");
        }

        if (!extendsApprovedTemporary)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "An extension prolongs an approved temporary request.",
                field: "extendsRequestId");
        }

        if (extendedEnd is not { } current)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The extended request has no end to prolong.",
                field: "extendsRequestId");
        }

        if (newEnd is not { } last || last <= current)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "An extension must end after the request it prolongs.",
                field: "temporaryEndDate");
        }

        Kind = RequestKind.Extension;
        ExtendsRequestId = id;
        TargetStartDate = current.AddDays(1);
        TemporaryEndDate = last;
        ReplacesEmployeeId = null;
        TerminatesEmployeeId = null;
        TerminationDate = null;
        TerminationKind = null;
    }

    /// <summary>V2-042. A termination names an active employee, the day it takes effect and its kind.</summary>
    public void PlanAsTermination(
        Guid? employeeId,
        bool employeeActive,
        DateOnly? date,
        Org.TerminationKind? kind)
    {
        if (employeeId is not { } id || id == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A termination names the employee who leaves.",
                field: "terminatesEmployeeId");
        }

        if (!employeeActive)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That employee is no longer on the roster.",
                field: "terminatesEmployeeId");
        }

        if (date is not { } effective)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A termination names the day it takes effect.",
                field: "terminationDate");
        }

        if (kind is not { } termination)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A termination names its kind: voluntary or involuntary.",
                field: "terminationKind");
        }

        Kind = RequestKind.Termination;
        TerminatesEmployeeId = id;
        TerminationDate = effective;
        TerminationKind = termination;
        TargetStartDate = effective;
        ReplacesEmployeeId = null;
        ExtendsRequestId = null;
        TemporaryEndDate = null;
    }

    /// <summary>
    /// V2-042. Only a request that opens a seat becomes a vacancy. An extension prolongs a hire and
    /// a termination ends one; neither is a search, and the schema of the vacancy would misstate it.
    /// </summary>
    public void EnsureCanBecomeVacancy()
    {
        if (Kind is RequestKind.Extension or RequestKind.Termination)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                "An extension or a termination does not become a vacancy.",
                field: "kind");
        }
    }

    /// <summary>The unit follows the position, exactly as it does for the person who fills it.</summary>
    public void FillPosition(Guid positionId, Guid unitId, Guid templateId)
    {
        if (positionId == Guid.Empty || unitId == Guid.Empty || templateId == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A request names a position, its unit and a job template.",
                field: positionId == Guid.Empty ? "positionId" : unitId == Guid.Empty ? "unitId" : "templateId");
        }

        PositionId = positionId;
        UnitId = unitId;
        TemplateId = templateId;
    }

    /// <summary>
    /// ORG-09. Raised for somebody else when the requester is not the person affected. The
    /// reporting chain is checked by the use case that owns it (T-032); this rule only keeps the
    /// request from naming the same person twice.
    /// </summary>
    public void RequestOnBehalfOf(Guid? employeeId)
    {
        if (employeeId is { } id && id == ReplacesEmployeeId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The person this request is raised for cannot be the person it replaces.",
                field: "onBehalfOfEmployeeId");
        }

        OnBehalfOfEmployeeId = employeeId;
    }

    /// <summary>
    /// REQ-04 and REQ-06. A draft is submitted; a rejected request is resubmitted into a new round,
    /// and the approvals of the round that was rejected stay where they are. Deleting them on
    /// resubmission would make the trail the story of the last attempt, which is not evidence.
    /// </summary>
    public void Submit()
    {
        ScheduledAt = null;
        SentAt = null;

        switch (Status)
        {
            case RequestStatus.Draft:
                Status = RequestStatus.PendingApproval;
                return;

            case RequestStatus.Rejected:
                ApprovalRound += 1;
                Status = RequestStatus.PendingApproval;
                return;

            default:
                throw new DomainException(
                    ErrorCodes.RequestStateInvalid,
                    $"Only a draft or a rejected request can be submitted; this one is {WordOf(Status)}.",
                    field: "status");
        }
    }

    /// <summary>
    /// V2-047. A draft can be scheduled instead of sent: it keeps its state and stores the instant the
    /// job will submit it. A date in the past is refused; a later schedule replaces the earlier one.
    /// </summary>
    public void Schedule(DateTimeOffset sendAt, DateTimeOffset now)
    {
        if (Status != RequestStatus.Draft)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only a draft is scheduled; this one is {WordOf(Status)}.",
                field: "status");
        }

        if (sendAt <= now)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The send date must be in the future.",
                field: "sendAt");
        }

        ScheduledAt = sendAt;
    }

    /// <summary>V2-047. Cancelling the schedule returns the request to a plain draft.</summary>
    public void CancelSchedule()
    {
        if (Status != RequestStatus.Draft || ScheduledAt is null)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                "Only a scheduled draft can cancel its schedule.",
                field: "status");
        }

        ScheduledAt = null;
    }

    /// <summary>
    /// REQ-07. Cancellation is for a request in flight or already approved, needs a reason, and stops
    /// at a vacancy: once the request became one, closing that vacancy is the way out, not erasing
    /// the request it came from. The caller supplies the vacancy fact, which arrives with the
    /// vacancy table; the rule is here either way.
    /// </summary>
    public void Cancel(string? reason, bool hasVacancy)
    {
        if (Status is not (RequestStatus.PendingApproval or RequestStatus.Approved))
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only a pending or approved request can be cancelled; this one is {WordOf(Status)}.",
                field: "status");
        }

        if (hasVacancy)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                "The request already became a vacancy; close that vacancy instead.",
                field: "status");
        }

        var why = (reason ?? string.Empty).Trim();
        if (why.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A cancellation needs a reason.",
                field: "reason");
        }

        Status = RequestStatus.Cancelled;
    }

    /// <summary>
    /// REQ-05 and V2-043. The chain has as many levels as it has approvers and the last one closes
    /// the request. A level before the last keeps it pending.
    /// </summary>
    public void RecordApproval(short level, short finalLevel)
    {
        EnsurePending();

        if (level == finalLevel)
        {
            Status = RequestStatus.Approved;
        }
    }

    /// <summary>REQ-06. A rejection needs a reason long enough to be read six months later.</summary>
    public void RecordRejection(string? reason)
    {
        EnsurePending();

        var why = (reason ?? string.Empty).Trim();
        if (why.Length < MinimumRejectionReasonLength)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                $"A rejection needs a reason of at least {MinimumRejectionReasonLength} characters.",
                field: "reason");
        }

        Status = RequestStatus.Rejected;
    }

    private void EnsurePending()
    {
        if (Status != RequestStatus.PendingApproval)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only a pending request can be decided; this one is {WordOf(Status)}.",
                field: "status");
        }
    }

    /// <summary>
    /// REQ-09. A request is filled when the vacancy it became closes as filled — not when it is
    /// converted, because converting announces the search and the search is what has to end.
    /// </summary>
    public void MarkFilled()
    {
        if (Status != RequestStatus.Approved)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only an approved request is filled by its vacancy; this one is {WordOf(Status)}.",
                field: "status");
        }

        Status = RequestStatus.Filled;
    }

    /// <summary>The schema's own word for the state, so a message says "rejected" and not "Rejected".</summary>
    public static string WordOf(RequestStatus status) => status switch
    {
        RequestStatus.Draft => "draft",
        RequestStatus.PendingApproval => "pending_approval",
        RequestStatus.Approved => "approved",
        RequestStatus.Rejected => "rejected",
        RequestStatus.Cancelled => "cancelled",
        _ => "filled",
    };

    /// <summary>
    /// The inverse of <see cref="WordOf"/>. Kept next to it so the database, the wire and the
    /// messages read the same list; two mappings of six words is one mapping that will drift.
    /// </summary>
    public static RequestStatus StatusFrom(string word) => word switch
    {
        "draft" => RequestStatus.Draft,
        "pending_approval" => RequestStatus.PendingApproval,
        "approved" => RequestStatus.Approved,
        "rejected" => RequestStatus.Rejected,
        "cancelled" => RequestStatus.Cancelled,
        "filled" => RequestStatus.Filled,
        _ => throw new ArgumentOutOfRangeException(nameof(word), word, "Not a request status."),
    };
}

