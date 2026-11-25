using Cantera.Application.Abstractions;
using Cantera.Domain.Iam;
using Cantera.Api.Security;

namespace Cantera.Api.Endpoints;

/// <summary>
/// The tenant's role catalogue. It is the first endpoint with a role guard, and that is
/// why it is here: T-007 has to prove FORBIDDEN against a real route, and inventing a route
/// outside the contract would have been worse than implementing one that is already declared.
/// </summary>
public static class RoleEndpoints
{
    public static IEndpointRouteBuilder MapRoleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/roles").WithTags("Roles");

        group.MapGet(string.Empty, async (CurrentSession session, IIdentityDirectory directory, CancellationToken cancellationToken) =>
            {
                var roles = await directory.ListRolesAsync(session.Require().TenantId, cancellationToken);

                return Results.Ok(roles.Select(role => new { role.Id, role.Key, role.Name, role.Fixed }));
            })
            .WithName("roles.list")
            .WithSummary("The five seeded roles")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
