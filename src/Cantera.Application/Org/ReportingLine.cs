using Cantera.Domain.Org;

namespace Cantera.Application.Org;

/// <summary>
/// ORG-04. The person above a position, expressed as who qualifies rather than as a name: a
/// <c>manager</c> when the line resolves to an employee with an account email, the tenant's
/// <c>approver</c> when the chair above is empty and the flow still needs somebody.
/// </summary>
public sealed record PositionManager(string Basis, Guid? EmployeeId, string? Email, string Name)
{
    public static PositionManager TenantApprover { get; } = new("approver", null, null, ReportingLine.TenantApproverName);
}

/// <summary>
/// One rule, two readers: the position list answers ORG-04 with it, and the approval chain answers
/// REQ-05 with it. Written once so the two cannot drift into "the chart says one manager and the
/// request waits for another".
/// </summary>
public static class ReportingLine
{
    public const string TenantApproverName = "Aprobador del tenant";

    /// <summary>
    /// The holder of each position, skipping anybody without a work email: an employee who cannot be
    /// recognized as an account cannot approve anything, so for this purpose the chair is empty.
    /// </summary>
    public static IReadOnlyDictionary<Guid, Employee> HoldersByPosition(IEnumerable<Employee> holders) =>
        holders
            .Where(holder => !string.IsNullOrWhiteSpace(holder.WorkEmail))
            .GroupBy(holder => holder.PositionId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(holder => holder.EmployeeNumber, StringComparer.Ordinal).First());

    public static PositionManager ManagerOf(Position position, IReadOnlyDictionary<Guid, Employee> holders) =>
        position.ParentPositionId is { } parent && holders.TryGetValue(parent, out var holder)
            ? new PositionManager("manager", holder.Id, holder.WorkEmail, holder.FullName)
            : PositionManager.TenantApprover;

    /// <summary>
    /// ORG-09. The person directly above an employee: the manager override when it is set, because a
    /// direct assignment beats an org chart drawn months ago, and otherwise the holder of the parent
    /// position. Null at the top of the tree, where nobody is above.
    /// </summary>
    public static Employee? DirectManagerOf(
        Employee employee,
        IReadOnlyDictionary<Guid, Employee> byId,
        IReadOnlyDictionary<Guid, Position> positionsById,
        IReadOnlyDictionary<Guid, Employee> holders)
    {
        if (employee.ManagerId is { } managerId
            && managerId != employee.Id
            && byId.TryGetValue(managerId, out var manager))
        {
            return manager;
        }

        if (positionsById.TryGetValue(employee.PositionId, out var position)
            && position.ParentPositionId is { } parentId
            && holders.TryGetValue(parentId, out var holder)
            && holder.Id != employee.Id)
        {
            return holder;
        }

        return null;
    }

    /// <summary>
    /// Everybody above an employee, nearest first. The seen set is not decoration: an override that
    /// points back down the line would otherwise walk forever, and a report that hangs is worse than
    /// a report that omits.
    /// </summary>
    public static IReadOnlyList<Employee> ChainOf(
        Employee employee,
        IReadOnlyDictionary<Guid, Employee> byId,
        IReadOnlyDictionary<Guid, Position> positionsById,
        IReadOnlyDictionary<Guid, Employee> holders)
    {
        var chain = new List<Employee>();
        var seen = new HashSet<Guid> { employee.Id };
        var current = employee;

        while (DirectManagerOf(current, byId, positionsById, holders) is { } next && seen.Add(next.Id))
        {
            chain.Add(next);
            current = next;
        }

        return chain;
    }
}
