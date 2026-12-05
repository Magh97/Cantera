using Cantera.Api.Security;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// V2-002. The list is the first place the organization scope is load-bearing: a client user sees
/// its organization, an agency recruiter the clients assigned to it, and an administrator every
/// organization of the tenant. A user with no membership sees an empty list, not the tenant.
/// </summary>
public static class OrganizationsEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/organizations", async (
                CurrentSession session,
                IOrganizationScope scope,
                CancellationToken cancellationToken) =>
            {
                var user = session.Require();
                var organizations = await scope.ListAsync(
                    user.Id,
                    user.Roles.Contains(RoleKeys.Administrator),
                    cancellationToken);

                return Results.Ok(organizations);
            })
            .WithName("organizations.list")
            .WithSummary("Organizations the signed-in account can see")
            .RequireSignedIn();

        return endpoints;
    }
}
