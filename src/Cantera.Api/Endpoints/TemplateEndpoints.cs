using Cantera.Api.Security;
using Cantera.Application.Catalogs.Templates;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// TPL-01 to TPL-06. Reading the catalog is open to any signed-in account; writing it is the
/// recruiter's and the administrator's. The edit produces a version instead of rewriting, so a
/// vacancy published last month still cites the text it was published with.
/// </summary>
public static class TemplateEndpoints
{
    private sealed record TemplateRequest(
        string? Name,
        string? Purpose,
        string? Description,
        Guid PositionId,
        decimal SalaryMin,
        decimal SalaryMax,
        IReadOnlyList<string>? Responsibilities,
        IReadOnlyList<SkillRequest>? Skills);

    private sealed record SkillRequest(string? Name, bool Required);

    public static IEndpointRouteBuilder MapTemplateEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/job-templates").WithTags("Catalogs");

        group.MapGet("/", async (TemplateHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(cancellationToken)))
            .WithName("jobTemplates.list")
            .WithSummary("List job templates")
            .RequireSignedIn();

        group.MapGet("/{id:guid}", async (Guid id, TemplateHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.GetAsync(id, cancellationToken)))
            .WithName("jobTemplates.get")
            .WithSummary("Read a template with its current version")
            .RequireSignedIn();

        group.MapPost("/", async (
                TemplateRequest request, CurrentSession session, TemplateHandlers handler, CancellationToken cancellationToken) =>
            {
                var created = await handler.CreateAsync(session.Require().Id, Draft(request), cancellationToken);
                return Results.Created($"/api/v1/job-templates/{created.Id}", created);
            })
            .WithName("jobTemplates.create")
            .WithSummary("Create a job template with responsibilities, skills, band and documents")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPatch("/{id:guid}", async (
                Guid id,
                TemplateRequest request,
                CurrentSession session,
                TemplateHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ReviseAsync(id, session.Require().Id, Draft(request), cancellationToken)))
            .WithName("jobTemplates.revise")
            .WithSummary("Edit a template, producing a new version")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/clone", async (
                Guid id,
                CurrentSession session,
                TemplateHandlers handler,
                CancellationToken cancellationToken) =>
            {
                var clone = await handler.CloneAsync(id, session.Require().Id, cancellationToken);
                return Results.Created($"/api/v1/job-templates/{clone.Id}", clone);
            })
            .WithName("jobTemplates.clone")
            .WithSummary("Clone a template at version 1 with its responsibilities, skills and documents")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }

    private static TemplateDraft Draft(TemplateRequest request) => new(
        request.Name,
        request.Purpose,
        request.Description,
        request.PositionId,
        request.SalaryMin,
        request.SalaryMax,
        request.Responsibilities,
        request.Skills?.Select(skill => new TemplateSkillDraft(skill.Name, skill.Required)).ToList());
}
