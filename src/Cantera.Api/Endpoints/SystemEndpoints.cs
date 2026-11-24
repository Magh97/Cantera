namespace Cantera.Api.Endpoints;

/// <summary>
/// SYS-01. Liveness answers without touching the database, so it can distinguish a
/// dead process from a sick database. Readiness and version arrive with T-008.
/// </summary>
public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/health").WithTags("Health");

        group.MapGet("/live", () => Results.Ok(new { status = "live" }))
            .WithName("health.live")
            .WithSummary("Liveness probe")
            .AllowAnonymous();

        return endpoints;
    }
}
