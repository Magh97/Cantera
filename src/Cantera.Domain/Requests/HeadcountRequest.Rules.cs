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
}
