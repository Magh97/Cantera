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
}
