using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Org;

namespace Cantera.Application.Org.Chart;

public sealed record ChartHolder(Guid Id, string EmployeeNumber, string FullName, EmployeeStatus Status);

public sealed record ChartPosition(
    Guid Id,
    string Code,
    string Title,
    Guid UnitId,
    Guid? ParentPositionId,
    bool SingleHeadcount,
    IReadOnlyList<ChartHolder> Holders);

public sealed record ChartUnit(
    Guid Id,
    string Code,
    string Name,
    Guid? ParentId,
    Guid? OrganizationId,
    string Kind,
    ChartHolder? Manager,
    IReadOnlyList<ChartPosition> Positions,
    IReadOnlyList<ChartUnit> Children);

public sealed record Chart(IReadOnlyList<ChartUnit> Roots, int TotalPositions, bool IncludeTerminated);

/// <summary>
/// ORG-14's data: units nested, each with its positions and their active holders, and the reporting
/// edge kept as an identifier so the graph can draw it without a second call.
/// </summary>
public interface IChartDirectory
{
    Task<Chart> LoadAsync(Guid? unitId, bool includeTerminated, CancellationToken cancellationToken);

    /// <summary>Positions inside scope, for the cap. Counting first avoids building a tree we refuse.</summary>
    Task<int> CountPositionsAsync(Guid? unitId, bool includeTerminated, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid unitId, CancellationToken cancellationToken);
}

/// <summary>
/// RN-61. Above five hundred positions the answer is `CHART_TOO_LARGE` with the number, not a tree
/// that silently stops: a truncated chart looks complete, which is the worst thing a chart can do.
/// </summary>
public sealed class ChartHandlers(IChartDirectory chart)
{
    public const int MaximumPositions = 500;

    public async Task<Chart> HandleAsync(Guid? unitId, bool includeTerminated, CancellationToken cancellationToken)
    {
        var total = await chart.CountPositionsAsync(unitId, includeTerminated, cancellationToken);

        if (total > MaximumPositions)
        {
            throw new DomainException(
                ErrorCodes.ChartTooLarge,
                $"The scope holds {total} positions and the chart draws at most {MaximumPositions}. Narrow it to a unit.",
                field: "unitId");
        }

        if (unitId is { } scope && !await chart.ExistsAsync(scope, cancellationToken))
        {
            throw new DomainException(ErrorCodes.NotFound, "The unit does not exist.", field: "unitId");
        }

        return await chart.LoadAsync(unitId, includeTerminated, cancellationToken);
    }
}

