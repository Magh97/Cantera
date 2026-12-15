using Cantera.Api.Security;
using Cantera.Application.Exports;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>SYS-08. The zip is the answer; the administrator downloads it, not a link to a job.</summary>
public static class ExportEndpoints
{
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/exports", async (
                ExportHandler handler,
                CancellationToken cancellationToken) =>
            {
                var export = await handler.HandleAsync(cancellationToken);
                return Results.File(export.Content, "application/zip", export.FileName);
            })
            .WithName("exports.create")
            .WithSummary("Export the tenant's candidates, applications, contracts and stored files")
            .RequireRateLimiting("exports")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
