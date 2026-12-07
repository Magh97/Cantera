namespace Cantera.Domain.Org;

public enum EmployeeStatus
{
    Active,
    Terminated,
}

public enum TerminationKind
{
    Voluntary,
    Involuntary,
}

/// <summary>
/// ORG-07. A row in the staff roster, not an HR record: number, name, work email, position,
/// unit, hire date and, when it applies, the termination. Salary and national identifiers are
/// deliberately absent (ADR-0009): this roster exists to answer who works where and who left,
/// and a payroll field would turn it into a second master nobody maintains.
/// </summary>
public sealed partial class Employee
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string EmployeeNumber { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? WorkEmail { get; set; }

    public Guid PositionId { get; set; }

    public Guid UnitId { get; set; }

    /// <summary>Direct manager override. When null, the manager is derived from the position line (T-030).</summary>
    public Guid? ManagerId { get; set; }

    public DateOnly HireDate { get; set; }

    public EmployeeStatus Status { get; set; } = EmployeeStatus.Active;

    public TerminationKind? TerminationKind { get; set; }

    public DateOnly? TerminationDate { get; set; }

    public string? TerminationReason { get; set; }

    /// <summary>V2-075 and V2-077. A departure approved or a temporary end still waiting for its day.</summary>
    public DateOnly? ScheduledTerminationDate { get; set; }

    public TerminationKind? ScheduledTerminationKind { get; set; }

    public string? ScheduledTerminationReason { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }
}

