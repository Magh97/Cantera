using Cantera.Api.Security;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// SCR-01, SCR-02 and SCR-08. The catalogue reads for anyone signed in; writing the tree is the
/// recruiter's work. The editor saves the definition whole, conditions included, because a half
/// edited tree is a tree whose dependent questions show at the wrong time.
/// </summary>
public static class QuestionnaireEndpoints
{
    private sealed record AttachQuestionnairesRequest(Guid? GeneralQuestionnaireId, Guid? JobQuestionnaireId);

    public static IEndpointRouteBuilder MapQuestionnaireEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/questionnaires").WithTags("Questionnaires");

        group.MapGet("/", async (
                string? scope,
                Guid? templateId,
                QuestionnaireHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListAsync(scope, templateId, cancellationToken)))
            .WithName("questionnaires.list")
            .WithSummary("List questionnaires by scope and template")
            .RequireSignedIn();

        group.MapGet("/{id:guid}", async (
                Guid id,
                QuestionnaireHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.GetAsync(id, cancellationToken)))
            .WithName("questionnaires.get")
            .WithSummary("Questionnaire with its questions and conditions")
            .RequireSignedIn();

        group.MapPost("/", async (
                QuestionnaireDraft draft,
                QuestionnaireHandlers handlers,
                CancellationToken cancellationToken) =>
            {
                var created = await handlers.CreateAsync(draft, cancellationToken);
                return Results.Created($"/api/v1/questionnaires/{created.Id}", created);
            })
            .WithName("questionnaires.create")
            .WithSummary("Create a general or job questionnaire")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPatch("/{id:guid}", async (
                Guid id,
                QuestionnaireDraft draft,
                QuestionnaireHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReplaceAsync(id, draft, cancellationToken)))
            .WithName("questionnaires.update")
            .WithSummary("Edit a questionnaire, producing a new version when it is in use")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapPut("/vacancies/{id:guid}/questionnaires", async (
                Guid id,
                AttachQuestionnairesRequest request,
                VacancyQuestionnaireHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.AttachAsync(
                    id, request.GeneralQuestionnaireId, request.JobQuestionnaireId, cancellationToken)))
            .WithName("vacancies.questionnaires")
            .WithSummary("Attach the general and job questionnaire versions")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapGet("/vacancies/{id:guid}/questionnaires", async (
                Guid id,
                VacancyQuestionnaireHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReadAsync(id, cancellationToken)))
            .WithName("vacancies.questionnaires.read")
            .WithSummary("Effective questionnaires and the merged question list")
            .RequireSignedIn();

        return endpoints;
    }
}
