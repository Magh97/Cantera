using Cantera.Api.Security;
using Cantera.Application.Vacancies;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// JOB-01 and JOB-08. Turning an approved request into a vacancy is the recruiter's act: once a
/// vacancy exists it can be published, and publishing is what the outside world sees.
/// </summary>
public static class VacancyEndpoints
{
    private sealed record CreateVacancyRequest(
        Guid RequestId,
        short? Openings,
        DateOnly? TargetDate,
        string? Visibility);

    private sealed record SelectChannelRequest(Guid ChannelId, Guid PublicationTemplateId);

    private sealed record RecordPublicationRequest(
        Guid ChannelId,
        string? Url,
        decimal? Cost,
        string? Status);

    public static IEndpointRouteBuilder MapVacancyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/vacancies").WithTags("Vacancies");

        group.MapPost("/", async (
                CreateVacancyRequest request,
                CreateVacancyHandler handler,
                CancellationToken cancellationToken) =>
            {
                var created = await handler.HandleAsync(
                    new CreateVacancyCommand(request.RequestId, request.Openings, request.TargetDate, request.Visibility),
                    cancellationToken);

                return Results.Created($"/api/v1/vacancies/{created.Id}", created);
            })
            .WithName("vacancies.create")
            .WithSummary("Create a vacancy from an approved request, freezing its template")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/channels", async (
                Guid id,
                SelectChannelRequest request,
                SelectChannelHandler handler,
                CancellationToken cancellationToken) =>
            {
                var selected = await handler.HandleAsync(
                    new SelectChannelCommand(id, request.ChannelId, request.PublicationTemplateId),
                    cancellationToken);

                return Results.Created($"/api/v1/vacancies/{id}/channels/{selected.Id}", selected);
            })
            .WithName("vacancies.selectChannel")
            .WithSummary("Select a channel and the publication template that renders it")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/publications", async (
                Guid id,
                RecordPublicationRequest request,
                CurrentSession session,
                RecordPublicationHandler handler,
                CancellationToken cancellationToken) =>
            {
                var recorded = await handler.HandleAsync(
                    session.Require().Id,
                    new RecordPublicationCommand(id, request.ChannelId, request.Url, request.Cost, request.Status),
                    cancellationToken);

                return Results.Created($"/api/v1/vacancies/{id}/publications/{recorded.Id}", recorded);
            })
            .WithName("vacancies.recordPublication")
            .WithSummary("Render the text for a channel and record where it was published")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
