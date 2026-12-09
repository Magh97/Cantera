using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;

namespace Cantera.Application.Requests;

/// <summary>
/// How an account qualifies for a level, or nothing when it does not. One function, because the
/// inbox and the decision must agree: a request the tray offers must be one the decision accepts.
/// </summary>
public static class ApprovalBasis
{
    public static string? For(SessionUser actor, ExpectedApprover expected) => expected.Basis switch
    {
        "manager" => string.Equals(actor.Email, expected.Email, StringComparison.OrdinalIgnoreCase) ? "manager" : null,
        "fixed" => actor.Id == expected.UserId ? "fixed" : null,
        "automatic" => null,
        "approver" => actor.Roles.Contains(RoleKeys.Approver) ? "approver" : null,
        _ => actor.Roles.Contains(RoleKeys.Direction) ? "direction" : null,
    };
}

/// <summary>
/// Who a level is waiting for. <c>Basis</c> is how the person qualifies, not what they are called:
/// <c>manager</c> when the line decides, <c>fixed</c> when the unit or organization names the account,
/// <c>approver</c> when the tenant stands in for a chair with nobody in it, <c>direction</c> at the last
/// level.
/// </summary>
public sealed record ExpectedApprover(
    short Level,
    string Basis,
    Guid? EmployeeId,
    string? Email,
    string Name,
    Guid? UserId = null)
{
    public static ExpectedApprover TenantApprover { get; } = new(1, "approver", null, null, "Aprobador del tenant");

    /// <summary>V2-044. The level nobody holds approves itself; it never reaches an inbox.</summary>
    public static ExpectedApprover Automatic { get; } = new(1, "automatic", null, null, "Automático");

    public static ExpectedApprover Direction { get; } = new(2, "direction", null, null, "Dirección");
}

/// <summary>
/// ORG-04 and REQ-05. Level 1 is the holder of the position above this one, read from the reporting
/// line rather than guessed from a job title; when that chair has nobody — a root position, or a
/// manager who left — the tenant's approver answers instead of the flow ending in nobody, which is
/// what FLOWS.md F1 declares.
///
/// Level 2 is the direction role: the product wants dirección to answer, not one particular
/// director, or an approval would wait for somebody's holiday.
/// </summary>
public sealed class ApprovalChainResolver(
    IPositionDirectory positions,
    IEmployeeDirectory employees,
    IUnitDirectory units,
    IRequestApproverDirectory approvers)
{
    public async Task<IReadOnlyList<ExpectedApprover>> ResolveAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        var first = await FirstLevelAsync(request, cancellationToken);
        var unit = await units.FindAsync(request.UnitId, cancellationToken);
        var rows = await approvers.ListActiveAsync(request.UnitId, unit?.OrganizationId, cancellationToken);

        return BuildChain(first, Scoped(rows, request.UnitId, unit?.OrganizationId));
    }

    /// <summary>
    /// NFR-1.1. The same chains for a page of requests: positions, units, the active roster and
    /// the fixed approvers are read once and reused. The list used to resolve one request at a
    /// time, which made 63 pending requests pay ~190 round trips.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ExpectedApprover>>> ResolveManyAsync(
        IReadOnlyList<HeadcountRequest> requests, CancellationToken cancellationToken)
    {
        if (requests.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ExpectedApprover>>();
        }

        var positionsById = (await positions.ListAsync(null, cancellationToken))
            .ToDictionary(position => position.Id);
        var unitsById = (await units.ListAsync(null, cancellationToken))
            .ToDictionary(unit => unit.Id);
        var roster = await employees.ListAsync(null, null, EmployeeStatus.Active, cancellationToken);
        var holders = ReportingLine.HoldersByPosition(roster);
        var approverRows = await approvers.ListActiveAllAsync(cancellationToken);

        var chains = new Dictionary<Guid, IReadOnlyList<ExpectedApprover>>(requests.Count);

        foreach (var request in requests)
        {
            var first = positionsById.TryGetValue(request.PositionId, out var position)
                ? FirstLevel(position, holders)
                : ExpectedApprover.Automatic;
            var organizationId = unitsById.GetValueOrDefault(request.UnitId)?.OrganizationId;

            chains[request.Id] = BuildChain(
                first, Scoped(approverRows, request.UnitId, organizationId));
        }

        return chains;
    }

    public async Task<ExpectedApprover> FirstLevelAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        var position = await positions.FindAsync(request.PositionId, cancellationToken);
        if (position is null)
        {
            return ExpectedApprover.Automatic;
        }

        var holders = ReportingLine.HoldersByPosition(
            await employees.ListAsync(position.ParentPositionId, null, EmployeeStatus.Active, cancellationToken));

        return FirstLevel(position, holders);
    }

    private static ExpectedApprover FirstLevel(
        Position position, IReadOnlyDictionary<Guid, Employee> holders)
    {
        var manager = ReportingLine.ManagerOf(position, holders);

        return manager.Basis == "manager"
            ? new ExpectedApprover(1, "manager", manager.EmployeeId, manager.Email, manager.Name)
            : ExpectedApprover.Automatic;
    }

    /// <summary>
    /// The most specific scope with rows wins: a unit names its chain, otherwise the organization
    /// does, otherwise the tenant default. Mixing them would make a level mean two people.
    /// </summary>
    private static List<RequestApproverRow> Scoped(
        IReadOnlyList<RequestApproverRow> rows, Guid unitId, Guid? organizationId)
    {
        var scope = rows.Where(row => row.UnitId == unitId).ToList();

        if (scope.Count == 0)
        {
            scope = rows
                .Where(row => row.UnitId is null && row.OrganizationId == organizationId)
                .ToList();
        }

        if (scope.Count == 0)
        {
            scope = rows.Where(row => row.UnitId is null && row.OrganizationId is null).ToList();
        }

        return scope;
    }

    private static List<ExpectedApprover> BuildChain(
        ExpectedApprover first, IReadOnlyList<RequestApproverRow> scope)
    {
        var chain = new List<ExpectedApprover> { first };
        short level = 1;

        foreach (var row in scope.OrderBy(row => row.Level).ThenBy(row => row.FullName, StringComparer.Ordinal))
        {
            level++;
            chain.Add(new ExpectedApprover(level, "fixed", null, row.Email, row.FullName, row.UserId));
        }

        // Direction always closes the chain, whatever its length.
        chain.Add(new ExpectedApprover(++level, "direction", null, null, "Dirección"));

        return chain;
    }

    /// <summary>
    /// ORG-09's other half: the employee whose behalf the request is on, and who is above them.
    /// Read only when the request names somebody, so a request for oneself pays nothing.
    /// </summary>
    public async Task<OnBehalfOfView?> OnBehalfOfAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        if (request.OnBehalfOfEmployeeId is not { } id)
        {
            return null;
        }

        var employee = await employees.FindAsync(id, cancellationToken);
        if (employee is null)
        {
            return null;
        }

        var above = await AboveAsync(cancellationToken);
        var manager = ReportingLine.DirectManagerOf(employee, above.ById, above.PositionsById, above.Holders);

        return new OnBehalfOfView(employee.Id, employee.FullName, manager?.FullName);
    }

    /// <summary>The roster and the tree, loaded once: every question about a line needs both.</summary>
    private async Task<(IReadOnlyDictionary<Guid, Employee> ById, IReadOnlyDictionary<Guid, Position> PositionsById, IReadOnlyDictionary<Guid, Employee> Holders)> AboveAsync(
        CancellationToken cancellationToken)
    {
        var roster = await employees.ListAsync(null, null, EmployeeStatus.Active, cancellationToken);
        var tree = await positions.ListAsync(null, cancellationToken);

        return (
            roster.ToDictionary(employee => employee.Id),
            tree.ToDictionary(position => position.Id),
            ReportingLine.HoldersByPosition(roster));
    }
}
