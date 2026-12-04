using Cantera.Api.Security;
using Cantera.Application.Pipeline;

namespace Cantera.Api.Endpoints;

/// <summary>PIP-06. The pipeline is read by anyone signed in; moving cards is a separate action.</summary>
public static class VacancyPipelineEndpoints
{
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

        return endpoints;
    }
}
