using Cantera.Api.Security;
using Cantera.Application.Org.Positions;
using Cantera.Application.Org.Units;
using Cantera.Application.Primitives;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// ORG-01 to ORG-03 and ORG-05. Reading the organization is open to any signed-in account,
/// because a requester needs to see the units to ask for a position; changing it is the
/// recruiter's and the administrator's work.
/// </summary>
public static class OrganizationEndpoints
{
    private sealed record CreateUnitRequest(
        string? Code,
        string? Name,
        Guid? ParentId,
        Guid? OrganizationId,
        string? Kind,
        Guid? ManagerEmployeeId);

    private sealed record UpdateUnitRequest(
        Patch<string> Code,
        Patch<string> Name,
        Patch<Guid?> ParentId,
        Patch<bool> Active,
        Patch<Guid?> OrganizationId,
        Patch<string> Kind,
        Patch<Guid?> ManagerEmployeeId);

    private sealed record CreatePositionRequest(
        string? Code,
        string? Title,
        Guid UnitId,
        Guid? ParentPositionId,
        bool? SingleHeadcount);

    private sealed record UpdatePositionRequest(
        Patch<string> Code,
        Patch<string> Title,
        Patch<Guid> UnitId,
        Patch<Guid?> ParentPositionId,
        Patch<bool> SingleHeadcount,
        Patch<bool> Active);

    public static IEndpointRouteBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var units = endpoints.MapGroup("/org-units").WithTags("Organization");
        var positions = endpoints.MapGroup("/positions").WithTags("Organization");

        units.MapGet("/", async (bool? active, ListUnitsHandler handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(active, cancellationToken)))
            .WithName("orgUnits.list")
            .WithSummary("Unit tree")
            .RequireSignedIn();

        units.MapPost("/", async (CreateUnitRequest request, CreateUnitHandler handler, CancellationToken cancellationToken) =>
            {
                var unit = await handler.HandleAsync(
                    new CreateUnitCommand(
                        request.Code,
                        request.Name,
                        request.ParentId,
                        request.OrganizationId,
                        request.Kind,
                        request.ManagerEmployeeId),
                    cancellationToken);

                return Results.Created($"/api/v1/org-units/{unit.Id}", unit);
            })
            .WithName("orgUnits.create")
            .WithSummary("Create a unit")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Recruiter, RoleKeys.Administrator);

        units.MapPatch("/{id:guid}", async (
                Guid id,
                UpdateUnitRequest request,
                UpdateUnitHandler handler,
                CancellationToken cancellationToken) =>
            {
                var unit = await handler.HandleAsync(
                    new UpdateUnitCommand(
                        id,
                        request.Code,
                        request.Name,
                        request.ParentId,
                        request.Active,
                        request.OrganizationId,
                        request.Kind,
                        request.ManagerEmployeeId),
                    cancellationToken);

                return Results.Ok(unit);
            })
            .WithName("orgUnits.update")
            .WithSummary("Rename, reparent or deactivate a unit")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Recruiter, RoleKeys.Administrator);

        positions.MapGet("/", async (bool? active, ListPositionsHandler handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(active, cancellationToken)))
            .WithName("positions.list")
            .WithSummary("Positions with their reporting line")
            .RequireSignedIn();

        positions.MapPost("/", async (CreatePositionRequest request, CreatePositionHandler handler, CancellationToken cancellationToken) =>
            {
                var position = await handler.HandleAsync(
                    new CreatePositionCommand(
                        request.Code,
                        request.Title,
                        request.UnitId,
                        request.ParentPositionId,
                        request.SingleHeadcount),
                    cancellationToken);

                return Results.Created($"/api/v1/positions/{position.Id}", position);
            })
            .WithName("positions.create")
            .WithSummary("Create a position")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        positions.MapPatch("/{id:guid}", async (
                Guid id,
                UpdatePositionRequest request,
                UpdatePositionHandler handler,
                CancellationToken cancellationToken) =>
            {
                var position = await handler.HandleAsync(
                    new UpdatePositionCommand(
                        id,
                        request.Code,
                        request.Title,
                        request.UnitId,
                        request.ParentPositionId,
                        request.SingleHeadcount,
                        request.Active),
                    cancellationToken);

                return Results.Ok(position);
            })
            .WithName("positions.update")
            .WithSummary("Update a position, including its parent")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}


