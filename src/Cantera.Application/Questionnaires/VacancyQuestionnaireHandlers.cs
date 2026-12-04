using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;

namespace Cantera.Application.Questionnaires;

/// <summary>One answer as the capture screen sends it: the question's code and the value.</summary>
public sealed record ScreeningAnswer(string? Code, JsonNode? Value);

/// <summary>What the screen did with each question, so the client can mark the knockout and the flag.</summary>
public sealed record ScreeningQuestionOutcome(
    string Code,
    string Prompt,
    string Kind,
    bool Visible,
    bool Required,
    bool Knockout,
    bool RedFlag,
    bool Answered,
    bool KnockoutTriggered,
    bool RedFlagTriggered);

/// <summary>SCR-06 and SCR-07. The decision, the application's new result and whether it needs a look.</summary>
public sealed record ScreeningView(
    Guid DecisionId,
    Guid ApplicationId,
    string Result,
    bool NeedsReview,
    IReadOnlyList<ScreeningQuestionOutcome> Questions);

public sealed record ScreenApplicationCommand(
    IReadOnlyList<ScreeningAnswer>? Answers,
    string? Summary,
    IReadOnlyList<string>? Notes = null);

/// <summary>SCR-05. Which version of which questionnaire the vacancy answers, and whether it is explicit or inherited.</summary>
public sealed record QuestionnaireLinkView(Guid QuestionnaireId, int Version, string Name, bool Inherited);

/// <summary>
/// SCR-05. The vacancy's effective questionnaires and the merged, condition-resolved question list.
/// A vacancy without its own job questionnaire answers the active one of its template.
/// </summary>
public sealed record VacancyQuestionnaireView(
    Guid VacancyId,
    QuestionnaireLinkView? General,
    QuestionnaireLinkView? Job,
    IReadOnlyList<ResolvedQuestion> Questions);

public interface IVacancyQuestionnaireDirectory
{
    Task<VacancyQuestionnaireView> ReadAsync(Guid vacancyId, CancellationToken cancellationToken);

    Task<VacancyQuestionnaireView> ReadAsync(
        Guid vacancyId, IReadOnlyDictionary<string, JsonNode?> answers, CancellationToken cancellationToken);

    Task<VacancyQuestionnaireView> AttachAsync(
        Guid vacancyId, Guid? generalQuestionnaireId, Guid? jobQuestionnaireId, CancellationToken cancellationToken);

    Task<ScreeningView> ScreenAsync(
        Guid applicationId, ScreenApplicationCommand command, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>
/// T-065, SCR-04 and SCR-05. Attaching fixes a version, so a later edit writes a new version and does
/// not move the questions the vacancy already asks. Reading resolves what the vacancy uses: its own
/// link when it has one, the template's active job questionnaire when it does not, and the tenant's
/// active general questionnaire.
/// </summary>
public sealed class VacancyQuestionnaireHandlers(IVacancyQuestionnaireDirectory questionnaires)
{
    public Task<VacancyQuestionnaireView> ReadAsync(Guid vacancyId, CancellationToken cancellationToken) =>
        questionnaires.ReadAsync(vacancyId, cancellationToken);

    public Task<VacancyQuestionnaireView> AttachAsync(
        Guid vacancyId, Guid? generalQuestionnaireId, Guid? jobQuestionnaireId, CancellationToken cancellationToken) =>
        questionnaires.AttachAsync(vacancyId, generalQuestionnaireId, jobQuestionnaireId, cancellationToken);
}

/// <summary>T-066 and SCR-06. Capturing is the recruiter's action; the actor is the account behind it.</summary>
public sealed class ScreenApplicationHandler(IVacancyQuestionnaireDirectory questionnaires, IAuditContext auditContext)
{
    public Task<ScreeningView> HandleAsync(
        Guid applicationId, ScreenApplicationCommand command, CancellationToken cancellationToken)
    {
        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A screening has an actor; the endpoint is not guarded.");

        return questionnaires.ScreenAsync(applicationId, command, actorId, cancellationToken);
    }
}