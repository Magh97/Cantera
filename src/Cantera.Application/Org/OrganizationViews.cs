using Cantera.Application.Abstractions;
using Cantera.Domain.Org;

namespace Cantera.Application.Org;

public sealed record UnitView(
    Guid Id,
    string Code,
    string Name,
    Guid? ParentId,
    bool Active,
    Guid? OrganizationId,
    string Kind,
    Guid? ManagerEmployeeId)
{
    public static UnitView From(OrgUnit unit) => new(
        unit.Id,
        unit.Code,
        unit.Name,
        unit.ParentId,
        unit.Active,
        unit.OrganizationId,
        unit.Kind,
        unit.ManagerEmployeeId);
}

public sealed record PositionView(
    Guid Id,
    string Code,
    string Title,
    Guid UnitId,
    Guid? ParentPositionId,
    bool SingleHeadcount,
    bool Active)
{
    /// <summary>
    /// ORG-04, filled by the list: who the position reports to. A create or an update answers with
    /// the row it wrote and leaves this empty, because the line is a question about the whole tree
    /// and not about one row.
    /// </summary>
    public PositionManager? Manager { get; init; }

    public static PositionView From(Position position) => new(
        position.Id,
        position.Code,
        position.Title,
        position.UnitId,
        position.ParentPositionId,
        position.SingleHeadcount,
        position.Active);
}

/// <summary>
/// What the organization screens need from persistence, and nothing else. Each write is one
/// call that persists: the use case never opens a unit of work, because a half-saved tree is
/// a tree nobody can trust.
/// </summary>
public interface IUnitDirectory
{
    /// <summary>A selection list asks for active rows; a historical screen asks for all of them.</summary>
    Task<IReadOnlyList<OrgUnit>> ListAsync(bool? active, CancellationToken cancellationToken);

    Task<OrgUnit?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>True when the proposed parent is this unit or one of its descendants.</summary>
    Task<bool> WouldCreateCycleAsync(Guid unitId, Guid parentId, CancellationToken cancellationToken);

    Task<OrgUnit> AddAsync(OrgUnit unit, CancellationToken cancellationToken);

    Task UpdateAsync(OrgUnit unit, string? reason, CancellationToken cancellationToken);
}

public interface IPositionDirectory
{
    Task<IReadOnlyList<Position>> ListAsync(bool? active, CancellationToken cancellationToken);

    Task<Position?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>True when the proposed parent is this position or one of its descendants.</summary>
    Task<bool> WouldCreateCycleAsync(Guid positionId, Guid parentId, CancellationToken cancellationToken);

    Task<Position> AddAsync(Position position, CancellationToken cancellationToken);

    Task UpdateAsync(Position position, CancellationToken cancellationToken);
}


