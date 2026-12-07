using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Domain.Org;

namespace Cantera.Application.Interviews;

/// <summary>V2-056. Who the hierarchy places at one stage, and whether that person has an account.</summary>
public sealed record InterviewEvaluatorSuggestion(
    Guid? UserId,
    string Name,
    string? Email,
    string Basis,
    short Level);

/// <summary>
/// V2-056. The evaluator of a stage is the holder of the Nth position above the vacancy: level 1 is
/// the direct manager, level 2 the manager above, and so on. The link to an account is the work email,
/// which is the only bridge the schema has between a person and a user.
/// </summary>
public sealed class InterviewEvaluatorResolver(
    IPositionDirectory positions,
    IEmployeeDirectory employees,
    IIdentityGateway identity)
{
    public async Task<InterviewEvaluatorSuggestion?> ResolveAsync(
        Guid positionId, short level, CancellationToken cancellationToken)
    {
        var tree = (await positions.ListAsync(null, cancellationToken)).ToDictionary(position => position.Id);

        if (!tree.TryGetValue(positionId, out var current))
        {
            return null;
        }

        for (var step = 0; step < level; step++)
        {
            if (current.ParentPositionId is not { } parentId
                || !tree.TryGetValue(parentId, out var next))
            {
                return null;
            }

            current = next;
        }

        var roster = await employees.ListAsync(null, null, EmployeeStatus.Active, cancellationToken);
        var holders = ReportingLine.HoldersByPosition(roster);

        if (!holders.TryGetValue(current.Id, out var employee)
            || string.IsNullOrWhiteSpace(employee.WorkEmail))
        {
            return null;
        }

        var account = await identity.FindByEmailAsync(
            employee.WorkEmail.Trim().ToLowerInvariant(), cancellationToken);

        return new InterviewEvaluatorSuggestion(
            account?.Id, employee.FullName, employee.WorkEmail, "hierarchy", level);
    }
}
