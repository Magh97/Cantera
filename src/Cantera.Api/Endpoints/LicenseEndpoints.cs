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
    public static IEndpointRouteBuilder MapLicenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/license", (ILicenseStatusReader reader) =>
                Results.Ok(LicenseView.From(reader.Read())))
            .WithName("license.read")
            .WithSummary("Current license status: state, seats, issue and expiry")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
