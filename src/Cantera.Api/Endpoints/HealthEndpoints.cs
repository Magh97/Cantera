using Cantera.Api.Security;
using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// V2-030. The health questionnaire editor. The version is the unit of publishing: a draft accepts
/// changes, a published version is read-only, and retiring it leaves the tenant without one until the
/// next draft is published.
/// </summary>
public static class HealthEndpoints
{
    private sealed record QuestionRequest(
        string? Key,
        string? Text,
        string? HelpText,
        string? Kind,
        short? Position,
        bool? Required,
        bool? Active);

    private sealed record OptionRequest(
        string? Key,
        string? Label,
        short? Position,
        bool? Active);

    private sealed record RuleRequest(
        string? Key,
        string? Name,
        Guid? QuestionId,
        Guid? OptionId,
        string? ProcedureKey,
        string? Priority,
        string? AlertText,
        bool? Active);

    private sealed record ConditionRequest(
        Guid? ParentQuestionId,
        Guid? ParentOptionId,
        string? Effect);

    private sealed record AnswerRequest(
        Guid QuestionId,
        Guid? OptionId,
        string? TextValue,
        decimal? NumberValue,
        bool? BooleanValue);

    private sealed record ProcedureUpdateRequest(
        string? Priority,
        string? Notes,
        Guid? AssignedTo);

    private sealed record ProcedureAttendRequest(string? Note);

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/health")
            .WithTags("Health")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/questionnaires", async (
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.ListAsync(cancellationToken)))
            .WithName("health.questionnaires")
            .WithSummary("The questionnaire versions");

        group.MapGet("/questionnaires/{id:guid}", async (
                Guid id,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.GetAsync(id, cancellationToken)))
            .WithName("health.questionnaire")
            .WithSummary("One questionnaire version with its questions and options");

        group.MapPost("/questionnaires", async (
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.CreateDraftAsync(cancellationToken)))
            .WithName("health.questionnaires.create")
            .WithSummary("Create the next draft version");

        group.MapPost("/questionnaires/{id:guid}/publish", async (
                Guid id,
                IHealthQuestionnaireDirectory directory,
                IAuditContext audit,
                CancellationToken cancellationToken) =>
            {
                var actor = audit.ActorId
                    ?? throw new DomainException(ErrorCodes.Forbidden, "Publishing needs a signed-in account.");

                return Results.Ok(await directory.PublishAsync(id, actor, cancellationToken));
            })
            .WithName("health.questionnaires.publish")
            .WithSummary("Publish a draft and retire the previous published version");

        group.MapPost("/questionnaires/{id:guid}/retire", async (
                Guid id,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.RetireAsync(id, cancellationToken)))
            .WithName("health.questionnaires.retire")
            .WithSummary("Retire the published version");

        group.MapPost("/questionnaires/{id:guid}/questions", async (
                Guid id,
                QuestionRequest request,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.AddQuestionAsync(id, Command(request), cancellationToken)))
            .WithName("health.questions.create")
            .WithSummary("Add a question to the draft");

        group.MapPatch("/questions/{id:guid}", async (
                Guid id,
                QuestionRequest request,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.UpdateQuestionAsync(id, Command(request), cancellationToken)))
            .WithName("health.questions.update")
            .WithSummary("Update a question of the draft");

        group.MapPost("/questions/{id:guid}/options", async (
                Guid id,
                OptionRequest request,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.AddOptionAsync(id, Command(request), cancellationToken)))
            .WithName("health.options.create")
            .WithSummary("Add an option to a question of the draft");

        group.MapPatch("/options/{id:guid}", async (
                Guid id,
                OptionRequest request,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.UpdateOptionAsync(id, Command(request), cancellationToken)))
            .WithName("health.options.update")
            .WithSummary("Update an option of the draft");

        group.MapGet("/rules", async (
                IHealthRuleDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.ListAsync(cancellationToken)))
            .WithName("health.rules")
            .WithSummary("The procedures opened by an answer");

        group.MapPost("/rules", async (
                RuleRequest request,
                IHealthRuleDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.CreateAsync(Command(request), cancellationToken)))
            .WithName("health.rules.create")
            .WithSummary("Create a rule that opens a procedure");

        group.MapPatch("/rules/{id:guid}", async (
                Guid id,
                RuleRequest request,
                IHealthRuleDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.UpdateAsync(id, Command(request), cancellationToken)))
            .WithName("health.rules.update")
            .WithSummary("Update a rule");

        group.MapGet("/rules/preview", async (
                Guid questionId,
                Guid optionId,
                IHealthRuleDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.PreviewAsync(questionId, optionId, cancellationToken)))
            .WithName("health.rules.preview")
            .WithSummary("The procedures an answer would open");

        group.MapPost("/questions/{id:guid}/conditions", async (
                Guid id,
                ConditionRequest request,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.AddConditionAsync(
                    id,
                    new HealthConditionCommand(request.ParentQuestionId, request.ParentOptionId, request.Effect),
                    cancellationToken)))
            .WithName("health.conditions.create")
            .WithSummary("Make a question visible or required after a parent answer");

        group.MapDelete("/conditions/{id:guid}", async (
                Guid id,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.RemoveConditionAsync(id, cancellationToken)))
            .WithName("health.conditions.delete")
            .WithSummary("Remove a condition from the draft");

        group.MapPost("/questionnaires/{id:guid}/resolve", async (
                Guid id,
                List<AnswerRequest> answers,
                IHealthQuestionnaireDirectory directory,
                CancellationToken cancellationToken) =>
                Results.Ok(await directory.ResolveAsync(
                    id,
                    answers.Select(answer => new HealthAnswerInput(
                        answer.QuestionId,
                        answer.OptionId,
                        answer.TextValue,
                        answer.NumberValue,
                        answer.BooleanValue)).ToList(),
                    cancellationToken)))
            .WithName("health.questionnaires.resolve")
            .WithSummary("Visibility, requirement and missing answers for a set of answers");

        group.MapGet("/procedures", async (
                string? status,
                string? priority,
                Guid? candidateId,
                Guid? ruleId,
                ListHealthProceduresHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    status, priority, candidateId, ruleId, cancellationToken)))
            .WithName("health.procedures")
            .WithSummary("The open and attended procedures of the queue");

        group.MapGet("/procedures/{id:guid}", async (
                Guid id,
                ReadHealthProcedureHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("health.procedures.read")
            .WithSummary("One procedure with its consultation log");

        group.MapPatch("/procedures/{id:guid}", async (
                Guid id,
                ProcedureUpdateRequest request,
                UpdateHealthProcedureHandler handler,
                IAuditContext audit,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    id,
                    new HealthProcedureUpdateCommand(request.Priority, request.Notes, request.AssignedTo),
                    Actor(audit),
                    cancellationToken)))
            .WithName("health.procedures.update")
            .WithSummary("Set the priority, the responsible or a note of an open procedure");

        group.MapPost("/procedures/{id:guid}/attend", async (
                Guid id,
                ProcedureAttendRequest request,
                AttendHealthProcedureHandler handler,
                IAuditContext audit,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    id, request.Note, Actor(audit), cancellationToken)))
            .WithName("health.procedures.attend")
            .WithSummary("Mark the procedure attended with its note");

        group.MapGet("/access-log", async (
                Guid? candidateId,
                ReadHealthAccessLogHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(candidateId, cancellationToken)))
            .WithName("health.access-log")
            .WithSummary("Who read which health record, why and when");

        group.MapGet("/dashboard", async (
                string? status,
                Guid? ruleId,
                ReadHealthDashboardHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(status, ruleId, cancellationToken)))
            .WithName("health.dashboard")
            .WithSummary("Progress, answer distribution, rules and procedures in one snapshot");

        group.MapGet("/export", async (
                string? status,
                Guid? ruleId,
                ExportHealthHandler handler,
                CancellationToken cancellationToken) =>
            {
                var file = await handler.HandleAsync(status, ruleId, cancellationToken);
                return Results.File(file.Content, file.ContentType, file.FileName);
            })
            .WithName("health.export")
            .WithSummary("Excel of the answers and procedures with the dashboard filters")
            .RequireRateLimiting("exports");

        return endpoints;
    }

    private static Guid Actor(IAuditContext audit) =>
        audit.ActorId
        ?? throw new DomainException(ErrorCodes.Forbidden, "This action needs a signed-in account.");

    private static HealthRuleCommand Command(RuleRequest request) => new(
        request.Key, request.Name, request.QuestionId, request.OptionId,
        request.ProcedureKey, request.Priority, request.AlertText, request.Active);

    private static HealthQuestionCommand Command(QuestionRequest request) => new(
        request.Key, request.Text, request.HelpText, request.Kind,
        request.Position, request.Required, request.Active);

    private static HealthOptionCommand Command(OptionRequest request) => new(
        request.Key, request.Label, request.Position, request.Active);
}
