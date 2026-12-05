namespace Cantera.Domain.Org;

/// <summary>
/// ORG-01. A node of the organization tree. The parent is what makes the chart a tree, so
/// the unit carries its own reference instead of a separate edges table: a unit has one
/// place in the structure, not several.
/// </summary>
public sealed partial class OrgUnit
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    /// <summary>V2. The business entity this unit belongs to; null on rows created before V2-003.</summary>
    public Guid? OrganizationId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>V2. direction, management, department or area.</summary>
    public string Kind { get; set; } = OrgUnitKinds.Department;

    /// <summary>V2. The named lead of the unit, an employee of the same tenant.</summary>
    public Guid? ManagerEmployeeId { get; set; }

    public Guid? ParentId { get; set; }

    public bool Active { get; set; } = true;
}

/// <summary>V2. The four labels the department tree accepts.</summary>
public static class OrgUnitKinds
{
    public const string Direction = "direction";

    public const string Management = "management";

    public const string Department = "department";

    public const string Area = "area";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Direction,
        Management,
        Department,
        Area,
    };
}

