using Cantera.Api.Security;
using Cantera.Application.Requests;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// V2-045. The catalogue of fixed approvers: a unit, an organization or the tenant default, a level
/// and an active account that holds the Aprobador role. Removing is deactivating; the trail keeps
/// the row.
/// </summary>
public static class RequestApproverEndpoints
{
    private sealed record ApproverRequest(
        Guid? OrganizationId,
        Guid? UnitId,
        short? Level,
        Guid? UserId,
        bool? Active);

    public static IEndpointRouteBuilder MapRequestApproverEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/request-approvers")
            .WithTags("Requests")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/", async (
                Guid? unitId,
                Guid? organizationId,
                ListRequestApproversHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(unitId, organizationId, cancellationToken)))
            .WithName("request-approvers.list")
            .WithSummary("The fixed approvers, optionally filtered by unit or organization");

        group.MapGet("/accounts", async (
                ListApproverAccountsHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(cancellationToken)))
            .WithName("request-approvers.accounts")
            .WithSummary("The active accounts that hold the Aprobador role");

        group.MapPost("/", async (
                ApproverRequest request,
                CreateRequestApproverHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(Command(request), cancellationToken)))
            .WithName("request-approvers.create")
            .WithSummary("Add a fixed approver to a unit, an organization or the tenant");

        group.MapPatch("/{id:guid}", async (
                Guid id,
                ApproverRequest request,
                UpdateRequestApproverHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, Command(request), cancellationToken)))
            .WithName("request-approvers.update")
            .WithSummary("Change the level, the account or the active flag");

        group.MapDelete("/{id:guid}", async (
                Guid id,
                DeactivateRequestApproverHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("request-approvers.deactivate")
            .WithSummary("Deactivate a fixed approver without deleting its row");

        return endpoints;
    }

    private static RequestApproverCommand Command(ApproverRequest request) => new(
        request.OrganizationId,
        request.UnitId,
        request.Level,
        request.UserId,
        request.Active);
}
