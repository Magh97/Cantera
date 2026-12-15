using Cantera.Api.Security;
using Cantera.Application.Search;

namespace Cantera.Api.Endpoints;

/// <summary>
/// The topbar search: three families, five rows each. It is a read for any signed-in account; the
/// tenant is bound by the guard and the row-level policy does the rest.
/// </summary>
public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/search", async (
                string? q,
                SearchQueries queries,
                CancellationToken cancellationToken) =>
                Results.Ok(await queries.HandleAsync(q, cancellationToken)))
            .WithTags("Search")
            .WithName("search.global")
            .WithSummary("Candidates, vacancies and employees by name, email, number or position")
            .RequireRateLimiting("search")
            .RequireSignedIn();

        return endpoints;
    }
}
