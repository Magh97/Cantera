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

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public Guid? ParentId { get; set; }

    public bool Active { get; set; } = true;
}

