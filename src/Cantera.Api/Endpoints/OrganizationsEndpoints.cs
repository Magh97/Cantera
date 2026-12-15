using Cantera.Api.Security;
using Cantera.Application.Org.Import;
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

        endpoints.MapPost("/organizations/{id:guid}/import", async (
                Guid id,
                IFormFile? file,
                bool? preview,
                OrganizationImportHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new Cantera.Domain.Common.DomainException(
                        Cantera.Domain.Common.ErrorCodes.ValidationFailed,
                        "The workbook is empty.",
                        field: "file");
                }

                if (file.Length > 10 * 1024 * 1024)
                {
                    throw new Cantera.Domain.Common.DomainException(
                        Cantera.Domain.Common.ErrorCodes.ValidationFailed,
                        "The workbook is larger than 10 MB.",
                        field: "file");
                }

                await using var content = file.OpenReadStream();
                return Results.Ok(await handler.HandleAsync(id, content, preview ?? false, cancellationToken));
            })
            .WithName("organizations.import")
            .WithSummary("Import the units, positions and employees of one organization")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
