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
    /// REQ-04. Only a draft is submitted, and only once. The fields are not copied anywhere on
    /// submit: they cannot change because no route edits a request after this point, which is a
    /// stronger freeze than a flag somebody has to remember to check.
    /// </summary>
    public void Submit()
    {
        if (Status != RequestStatus.Draft)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only a draft can be submitted; this request is {WordOf(Status)}.",
                field: "status");
        }

        Status = RequestStatus.PendingApproval;
    }

    /// <summary>REQ-05. The first level approves and the request stays pending; the second closes it.</summary>
    public void RecordApproval(short level)
    {
        EnsurePending();

        if (level == 2)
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

