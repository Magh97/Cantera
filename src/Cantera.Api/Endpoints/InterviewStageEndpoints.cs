using Cantera.Api.Security;
using Cantera.Application.Interviews;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// V2-055. The interview stages of a job profile. A template without its own stages answers the
/// global catalog; these routes write the template's own list.
/// </summary>
public static class InterviewStageEndpoints
{
    private sealed record StageRequest(string? Key, string? Name, short? Position, short? EvaluatorLevel, bool? Required, bool? Active);

    public static IEndpointRouteBuilder MapInterviewStageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/job-templates")
            .WithTags("Interviews")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/interview-stages", async (
                Guid id,
                ListInterviewStagesHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("interview-stages.list")
            .WithSummary("The stages of a job profile, or the global catalog");

        group.MapPost("/{id:guid}/interview-stages", async (
                Guid id,
                StageRequest request,
                CreateInterviewStageHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, Command(request), cancellationToken)))
            .WithName("interview-stages.create")
            .WithSummary("Add a stage to a job profile");

        var stages = endpoints.MapGroup("/interview-stages")
            .WithTags("Interviews")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        stages.MapPatch("/{id:guid}", async (
                Guid id,
                StageRequest request,
                UpdateInterviewStageHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, Command(request), cancellationToken)))
            .WithName("interview-stages.update")
            .WithSummary("Change a stage of a job profile");

        stages.MapDelete("/{id:guid}", async (
                Guid id,
                DeactivateInterviewStageHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("interview-stages.deactivate")
            .WithSummary("Deactivate a stage without deleting its row");

        return endpoints;
    }

    private static InterviewStageCommand Command(StageRequest request) => new(
        request.Key, request.Name, request.Position, request.EvaluatorLevel, request.Required, request.Active);
}
