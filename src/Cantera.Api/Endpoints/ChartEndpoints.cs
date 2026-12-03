using Cantera.Api.Security;
using Cantera.Application.Org.Chart;

namespace Cantera.Api.Endpoints;

/// <summary>
/// ORG-14. One response carries the three modes: the tree the graph draws, the rows the table
/// shows and the edges the tree uses. A separate call per mode would be three chances to disagree.
/// </summary>
public static class ChartEndpoints
{
    public static IEndpointRouteBuilder MapChartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/org-chart", async (
                Guid? unitId,
                bool? includeTerminated,
                ChartHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(unitId, includeTerminated ?? false, cancellationToken)))
            .WithName("orgChart.read")
            .WithSummary("Units, positions and active holders as a scoped tree")
            .RequireSignedIn();

        return endpoints;
    }
}
