using Cantera.Api.Security;
using Cantera.Application.Licensing;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// TEN-05 and ADR-0005. The licence is read from disk with the vendor's key and nothing else:
/// this endpoint reports what the file says, and the login route is where the refusal happens.
/// </summary>
public static class LicenseEndpoints
{
    private sealed record ActivateLicenseRequest(string? Document);

    public static IEndpointRouteBuilder MapLicenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/license", (ILicenseStatusReader reader) =>
                Results.Ok(LicenseView.From(reader.Read())))
            .WithName("license.read")
            .WithSummary("Current license status: state, seats, issue and expiry")
            .RequireRoles(RoleKeys.Administrator);

        endpoints.MapPost("/license/activate", async (
                ActivateLicenseRequest request,
                ActivateLicenseHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(request.Document, cancellationToken)))
            .WithName("license.activate")
            .WithSummary("Activate an offline license file and store it on disk")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
