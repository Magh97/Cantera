using Cantera.Api.Security;
using Cantera.Application.Pipeline;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>SCR-06, SCR-07 and SCR-09. Capturing and rejecting are the recruiter's work.</summary>
public static class ApplicationEndpoints
{
    private sealed record RejectApplicationRequest(string? ReasonCode);

    private sealed record MoveApplicationRequest(Guid ToStageId, string? ReasonCode);

    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/applications").WithTags("Applications");

        group.MapPost("/{id:guid}/screen", async (
                Guid id,
                ScreenApplicationCommand command,
                ScreenApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, command, cancellationToken)))
            .WithName("applications.screen")
            .WithSummary("Capture questionnaire answers and derive the screening result")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/reject", async (
                Guid id,
                RejectApplicationRequest request,
                RejectApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.ReasonCode, cancellationToken)))
            .WithName("applications.reject")
            .WithSummary("Reject an application with a reason code")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/reject", async (
                BulkRejectCommand command,
                BulkRejectHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(command, cancellationToken)))
            .WithName("applications.rejectBatch")
            .WithSummary("Reject several applications with one reason code and a per-row report")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/move", async (
                Guid id,
                MoveApplicationRequest request,
                MoveApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.ToStageId, request.ReasonCode, cancellationToken)))
            .WithName("applications.move")
            .WithSummary("Move the application to another allowed stage")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
