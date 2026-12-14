namespace Cantera.Domain.Requests;

public enum RequestKind
{
    New,
    Replacement,
    Temporary,
    Extension,
    Termination,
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

    /// <summary>
    /// The human folio: the kind prefix, the year and an eight-digit sequence, unique per tenant.
    /// It is assigned once, when the request is created, and never follows the status: a draft
    /// replacement is REP-2026-00000007 and stays REP when it is sent.
    /// </summary>
    public string Folio { get; set; } = string.Empty;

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

    /// <summary>V2-041. The last day of a temporary request or the new end of an extension.</summary>
    public DateOnly? TemporaryEndDate { get; set; }

    /// <summary>V2-041. The approved temporary request an extension prolongs.</summary>
    public Guid? ExtendsRequestId { get; set; }

    /// <summary>V2-041. The employee a termination request ends.</summary>
    public Guid? TerminatesEmployeeId { get; set; }

    /// <summary>V2-041. The day the termination takes effect, read by the employee rule.</summary>
    public DateOnly? TerminationDate { get; set; }

    /// <summary>V2-041. The kind of departure, using the employee's own list.</summary>
    public Org.TerminationKind? TerminationKind { get; set; }

    /// <summary>V2-041. The instant the scheduled request becomes pending; null when sent now.</summary>
    public DateTimeOffset? ScheduledAt { get; set; }

    /// <summary>V2-041. When the scheduled job actually sent it, so a retry cannot send twice.</summary>
    public DateTimeOffset? SentAt { get; set; }

    public RequestStatus Status { get; set; } = RequestStatus.Draft;

    /// <summary>REQ-07: a rejection opens the next round; the approvals of the old one stay.</summary>
    public short ApprovalRound { get; set; } = 1;

    public Guid RequesterId { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public List<RequestApproval> Approvals { get; } = [];
}
