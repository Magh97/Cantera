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
        "approver" => actor.Roles.Contains(RoleKeys.Approver) ? "approver" : null,
        _ => actor.Roles.Contains(RoleKeys.Direction) ? "direction" : null,
    };
}

/// <summary>
/// Who a level is waiting for. <c>Basis</c> is how the person qualifies, not what they are called:
/// <c>manager</c> when the line decides, <c>approver</c> when the tenant stands in for a chair with
/// nobody in it, <c>direction</c> at the second level.
/// </summary>
public sealed record ExpectedApprover(
    short Level,
    string Basis,
    Guid? EmployeeId,
    string? Email,
    string Name)
{
    public static ExpectedApprover TenantApprover { get; } = new(1, "approver", null, null, "Aprobador del tenant");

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
public sealed class ApprovalChainResolver(IPositionDirectory positions, IEmployeeDirectory employees)
{
    public async Task<IReadOnlyList<ExpectedApprover>> ResolveAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        return [await FirstLevelAsync(request, cancellationToken), ExpectedApprover.Direction];
    }

    public async Task<ExpectedApprover> FirstLevelAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        var position = await positions.FindAsync(request.PositionId, cancellationToken);
        if (position is null)
        {
            return ExpectedApprover.TenantApprover;
        }

        var holders = ReportingLine.HoldersByPosition(
            await employees.ListAsync(position.ParentPositionId, null, EmployeeStatus.Active, cancellationToken));

        var manager = ReportingLine.ManagerOf(position, holders);

        return manager.Basis == "manager"
            ? new ExpectedApprover(1, "manager", manager.EmployeeId, manager.Email, manager.Name)
            : ExpectedApprover.TenantApprover;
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
