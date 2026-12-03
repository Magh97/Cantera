namespace Cantera.Domain.Requests;

public enum RequestKind
{
    New,
    Replacement,
}

public enum RequestStatus
{
    Draft,
    PendingApproval,
    Approved,
    Rejected,
    Cancelled,
    Filled,
}

/// <summary>
/// REQ-01, REQ-03 and REQ-08. A request for one or more people, with the money and the reason
/// attached before anyone can approve it. The kind is not a label: a replacement names the person
/// who left, and the database refuses a replacement that names nobody (the trigger refuses one
/// that names somebody still on the roster), because "replacement" without a departure is a new
/// position wearing the wrong word.
/// </summary>
public sealed partial class HeadcountRequest
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public RequestKind Kind { get; set; }

    public Guid UnitId { get; set; }

    public Guid TemplateId { get; set; }

    public Guid PositionId { get; set; }

    public short Headcount { get; set; } = 1;

    public DateOnly? TargetStartDate { get; set; }

    public string Justification { get; set; } = string.Empty;

    /// <summary>Gross monthly cost of the whole request. numeric(19,4), in the tenant's currency.</summary>
    public decimal BudgetMonthly { get; set; }

    public string FundingSource { get; set; } = string.Empty;

    public Guid? ReplacesEmployeeId { get; set; }

    /// <summary>ORG-09: the person this request is raised on behalf of, when it is not for oneself.</summary>
    public Guid? OnBehalfOfEmployeeId { get; set; }

    public RequestStatus Status { get; set; } = RequestStatus.Draft;

    /// <summary>REQ-07: a rejection opens the next round; the approvals of the old one stay.</summary>
    public short ApprovalRound { get; set; } = 1;

    public Guid RequesterId { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public List<RequestApproval> Approvals { get; } = [];
}
