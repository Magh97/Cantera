using Cantera.Api.Security;
using Cantera.Application.Iam;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// G3. The second administrator's queue: the requester sees the open destructive actions and a
/// different administrator approves or rejects each one. The decision executes the action.
/// </summary>
public static class AdminApprovalEndpoints
{
    private sealed record RejectRequest(string? Reason);

    public static IEndpointRouteBuilder MapAdminApprovalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/admin-approvals").WithTags("Administration");

        group.MapGet("/", async (
                string? status,
                AdminApprovalHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(status, cancellationToken)))
            .WithName("admin-approvals.list")
            .WithSummary("Pending or decided destructive-action requests")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPost("/{id:guid}/approve", async (
                Guid id,
                CurrentSession session,
                AdminApprovalHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.DecideAsync(
                    id, session.Require().Id, approve: true, reason: null, cancellationToken)))
            .WithName("admin-approvals.approve")
            .WithSummary("Approve and execute a destructive action as a second administrator")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPost("/{id:guid}/reject", async (
                Guid id,
                RejectRequest request,
                CurrentSession session,
                AdminApprovalHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.DecideAsync(
                    id, session.Require().Id, approve: false, request.Reason, cancellationToken)))
            .WithName("admin-approvals.reject")
            .WithSummary("Reject a destructive action with its reason")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
