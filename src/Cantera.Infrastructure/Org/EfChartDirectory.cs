using Cantera.Application.Abstractions;
using Cantera.Application.Org.Chart;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// The chart in three queries: the units in scope, their positions, and the holders of those
/// positions. Nesting happens in memory over a list the size of the company, because a recursive
/// CTE for the tree would be faster only for trees that the cap already refuses.
/// </summary>
public sealed class EfChartDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IChartDirectory
{
    public async Task<int> CountPositionsAsync(Guid? unitId, bool includeTerminated, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var scope = await ScopeAsync(unitId, includeTerminated, cancellationToken);

        var count = await db.Positions
            .AsNoTracking()
            .CountAsync(
                position => scope.Contains(position.UnitId) && (includeTerminated || position.Active),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    public async Task<bool> ExistsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var exists = await db.OrgUnits.AsNoTracking().AnyAsync(unit => unit.Id == unitId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return exists;
    }

    public async Task<Chart> LoadAsync(Guid? unitId, bool includeTerminated, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var units = await db.OrgUnits
            .AsNoTracking()
            .Where(unit => includeTerminated || unit.Active)
            .ToListAsync(cancellationToken);

        var scope = Scoped(units, unitId);

        var positions = await db.Positions
            .AsNoTracking()
            .Where(position => scope.Contains(position.UnitId) && (includeTerminated || position.Active))
            .OrderBy(position => position.Code)
            .ToListAsync(cancellationToken);

        var positionIds = positions.Select(position => position.Id).ToList();

        var managerIds = units
            .Where(unit => unit.ManagerEmployeeId is not null)
            .Select(unit => unit.ManagerEmployeeId!.Value)
            .Distinct()
            .ToList();

        var managers = await db.Employees
            .AsNoTracking()
            .Where(employee => managerIds.Contains(employee.Id))
            .ToListAsync(cancellationToken);

        var managersById = managers.ToDictionary(
            employee => employee.Id,
            employee => new ChartHolder(
                employee.Id, employee.EmployeeNumber, employee.FullName, employee.Status));

        var holders = await db.Employees
            .AsNoTracking()
            .Where(employee => positionIds.Contains(employee.PositionId)
                && (includeTerminated || employee.Status == EmployeeStatus.Active))
            .OrderBy(employee => employee.EmployeeNumber)
            .ToListAsync(cancellationToken);

        var holdersByPosition = holders
            .GroupBy(employee => employee.PositionId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ChartHolder>)group
                    .Select(employee => new ChartHolder(employee.Id, employee.EmployeeNumber, employee.FullName, employee.Status))
                    .ToList());

        var positionsByUnit = positions
            .GroupBy(position => position.UnitId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ChartPosition>)group
                    .Select(position => new ChartPosition(
                        position.Id,
                        position.Code,
                        position.Title,
                        position.UnitId,
                        position.ParentPositionId,
                        position.SingleHeadcount,
                        holdersByPosition.GetValueOrDefault(position.Id) ?? []))
                    .ToList());

        var nodes = units
            .Where(unit => scope.Contains(unit.Id))
            .ToDictionary(
                unit => unit.Id,
                unit => new MutableUnit(
                    unit,
                    positionsByUnit.GetValueOrDefault(unit.Id) ?? [],
                    unit.ManagerEmployeeId is { } managerId
                        ? managersById.GetValueOrDefault(managerId)
                        : null));


        // Two passes on purpose: every child is attached before any node becomes a view, because a
        // single pass converts a parent before its children arrive and the order of the loop — the
        // code, alphabetically — decides whether the tree is complete.
        foreach (var node in nodes.Values)
        {
            if (node.Unit.ParentId is { } parentId && nodes.TryGetValue(parentId, out var parent))
            {
                parent.Children.Add(node);
            }
        }

        var roots = nodes.Values
            .Where(node => node.Unit.ParentId is not { } parentId || !nodes.ContainsKey(parentId))
            .OrderBy(node => node.Unit.Code, StringComparer.Ordinal)
            .Select(node => node.ToView())
            .ToList();

        await transaction.CommitAsync(cancellationToken);

        return new Chart(roots, positions.Count, includeTerminated);
    }

    private async Task<HashSet<Guid>> ScopeAsync(Guid? unitId, bool includeTerminated, CancellationToken cancellationToken)
    {
        var units = await db.OrgUnits
            .AsNoTracking()
            .Where(unit => includeTerminated || unit.Active)
            .ToListAsync(cancellationToken);

        return Scoped(units, unitId);
    }

    private static HashSet<Guid> Scoped(List<OrgUnit> units, Guid? unitId)
    {
        if (unitId is not { } root)
        {
            return units.Select(unit => unit.Id).ToHashSet();
        }

        var scope = new HashSet<Guid> { root };
        var grew = true;

        while (grew)
        {
            grew = false;

            foreach (var unit in units)
            {
                if (unit.ParentId is { } parentId && scope.Contains(parentId) && scope.Add(unit.Id))
                {
                    grew = true;
                }
            }
        }

        return scope;
    }

    private Guid TenantId() =>
        currentTenant.TenantId ?? throw new InvalidOperationException("The chart lives inside a tenant; none is bound.");

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(TenantId(), cancellationToken);

        return transaction;
    }

    private sealed class MutableUnit(
        OrgUnit unit,
        IReadOnlyList<ChartPosition> positions,
        ChartHolder? manager)
    {
        public OrgUnit Unit { get; } = unit;

        public List<MutableUnit> Children { get; } = [];

        public ChartUnit ToView() => new(
            Unit.Id,
            Unit.Code,
            Unit.Name,
            Unit.ParentId,
            Unit.OrganizationId,
            Unit.Kind,
            manager,
            positions,
            Children
                .OrderBy(child => child.Unit.Code, StringComparer.Ordinal)
                .Select(child => child.ToView())
                .ToList());
    }
}

