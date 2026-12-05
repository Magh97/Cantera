using Cantera.Api.Errors;
using Cantera.Domain.Common;
using Cantera.Infrastructure.System;

namespace Cantera.Api.Endpoints;

/// <summary>
/// SYS-01 and TEN-06. All three probes are anonymous: a monitor has no account, and a
/// version endpoint that needs a session is useless during the incident that needs it.
/// Readiness answers 503 when the database does not answer inside two seconds.
/// </summary>
public static class SystemEndpoints
{
    private static readonly TimeSpan ReadinessCeiling = TimeSpan.FromSeconds(2);

    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/health").WithTags("Health");

        group.MapGet("/live", () => Results.Ok(new { status = "live" }))
            .WithName("health.live")
            .WithSummary("Liveness probe")
            .AllowAnonymous();

        group.MapGet("/ready", async (SystemProbe probe, CancellationToken cancellationToken) =>
                await probe.CanReachDatabaseAsync(ReadinessCeiling, cancellationToken)
                    ? Results.Ok(new { status = "ready" })
                    : Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable))
            .WithName("health.ready")
            .WithSummary("Readiness probe, checks the database")
            .AllowAnonymous();

        group.MapGet("/version", async (
                HttpContext http,
                SystemProbe probe,
                CancellationToken cancellationToken) =>
            {
                var version = await probe.ReadVersionAsync(cancellationToken);

                return version is null
                    ? Results.Json(
                        ApiError.Of(http, ErrorCodes.TenantNotFound, "This host is not configured for a tenant."),
                        statusCode: StatusCodes.Status404NotFound)
                    : Results.Ok(version);
            })
            .WithName("health.version")
            .WithSummary("Tenant slug, application version and schema version for the resolved host")
            .AllowAnonymous();

        return endpoints;
    }
}
