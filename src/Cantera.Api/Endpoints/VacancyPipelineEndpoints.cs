using Cantera.Api.Security;
using Cantera.Application.Pipeline;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>PIP-06. The pipeline is read by anyone signed in; moving cards is a separate action.</summary>
public static class VacancyPipelineEndpoints
{
    private sealed record StagePatchRequest(string? Name, short? Position, short? SlaDays);

    public static IEndpointRouteBuilder MapVacancyPipelineEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/vacancies/{id:guid}/pipeline", async (
                Guid id,
                VacancyPipelineQueries pipelines,
                CancellationToken cancellationToken) =>
                Results.Ok(await pipelines.HandleAsync(id, cancellationToken)))
            .WithName("vacancies.pipeline")
            .WithSummary("Applications of the vacancy grouped by stage")
            .RequireSignedIn();

        endpoints.MapGet("/vacancies/{id:guid}/finalists", async (
                Guid id,
                VacancyPipelineQueries pipelines,
                CancellationToken cancellationToken) =>
                Results.Ok(await pipelines.FinalistsAsync(id, cancellationToken)))
            .WithName("vacancies.finalists")
            .WithSummary("Finalist comparison with screening, score, stage days and source")
            .RequireSignedIn();

        endpoints.MapGet("/pipeline-stages", async (
                StageHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(cancellationToken)))
            .WithName("pipelineStages.list")
            .WithSummary("Stage list with its SLA")
            .RequireRoles(RoleKeys.Administrator);

        endpoints.MapPatch("/pipeline-stages/{id:guid}", async (
                Guid id,
                StagePatchRequest request,
                StageHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.UpdateAsync(
                    id, new StagePatch(request.Name, request.Position, request.SlaDays), cancellationToken)))
            .WithName("pipelineStages.update")
            .WithSummary("Rename, reorder or set the SLA of a stage")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
