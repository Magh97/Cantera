namespace Cantera.Domain.Org;

/// <summary>
/// ORG-02 and ORG-03. A position belongs to a unit and may declare the position it reports
/// to; a position without a parent is the root of its line. <see cref="SingleHeadcount"/>
/// is what makes "two people in the same chair" a refusal instead of a report nobody reads.
/// </summary>
public sealed partial class Position
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid UnitId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public Guid? ParentPositionId { get; set; }

    public bool SingleHeadcount { get; set; } = true;

    public bool Active { get; set; } = true;
}

