using Cantera.Api.Security;
using Cantera.Application.Iam;
using Cantera.Application.Iam.Users;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// IAM-03, IAM-04 and IAM-06. Everything here is the administrator's: an installation is not
/// administered by whoever happens to be signed in.
/// </summary>
public static class UserEndpoints
{
    private sealed record CreateUserRequest(string? Email, string? FullName, string? Password, IReadOnlyCollection<string>? Roles);

    private sealed record UpdateUserRequest(
        Patch<string> FullName, Patch<string> Email, Patch<bool> Active, string? Reason);

    private sealed record SetRolesRequest(IReadOnlyCollection<string>? Roles);

    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/users").WithTags("Users");

        group.MapGet("/", async (
                int? page, int? size, CurrentSession session, UserAdministrationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(page ?? 1, size ?? 50, cancellationToken)))
            .WithName("users.list")
            .WithSummary("List user accounts")
            .RequireRoles(RoleKeys.Administrator);

        group.MapGet("/{id:guid}", async (Guid id, UserAdministrationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.GetAsync(id, cancellationToken)))
            .WithName("users.get")
            .WithSummary("Read one user")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPost("/", async (CreateUserRequest request, UserAdministrationHandlers handler, CancellationToken cancellationToken) =>
            {
                var created = await handler.CreateAsync(
                    request.Email, request.FullName, request.Roles, request.Password, cancellationToken);

                return Results.Created($"/api/v1/users/{created.User.Id}", created);
            })
            .WithName("users.create")
            .WithSummary("Create a user account")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPatch("/{id:guid}", async (
                Guid id,
                UpdateUserRequest request,
                CurrentSession session,
                UserAdministrationHandlers handler,
                AdminApprovalHandlers approvals,
                CancellationToken cancellationToken) =>
            {
                if (request.Active.IsSet && !request.Active.Value)
                {
                    if (request.FullName.IsSet || request.Email.IsSet)
                    {
                        throw new DomainException(
                            ErrorCodes.ValidationFailed,
                            "A deactivation is requested on its own; edit the profile first.",
                            field: "active");
                    }

                    var approval = await approvals.RequestUserDeactivationAsync(
                        id, request.Reason, session.Require().Id, cancellationToken);

                    return Results.Json(approval, statusCode: StatusCodes.Status202Accepted);
                }

                var updated = await handler.UpdateAsync(
                    id, session.Require().Id, request.FullName, request.Email, request.Active, cancellationToken);

                return Results.Ok(updated);
            })
            .WithName("users.update")
            .WithSummary("Update name, active flag or password reset requirement")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPost("/{id:guid}/reset-password", async (
                Guid id, UserAdministrationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(new { temporaryPassword = await handler.ResetPasswordAsync(id, cancellationToken) }))
            .WithName("users.resetPassword")
            .WithSummary("Issue a temporary credential and revoke sessions")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPut("/{id:guid}/roles", async (
                Guid id,
                SetRolesRequest request,
                CurrentSession session,
                UserAdministrationHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(new
                {
                    roles = await handler.SetRolesAsync(id, session.Require().Id, request.Roles, cancellationToken),
                }))
            .WithName("users.setRoles")
            .WithSummary("Replace the role set of a user")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
