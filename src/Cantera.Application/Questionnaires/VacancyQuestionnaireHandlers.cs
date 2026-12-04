namespace Cantera.Application.Questionnaires;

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

    Task<VacancyQuestionnaireView> AttachAsync(
        Guid vacancyId, Guid? generalQuestionnaireId, Guid? jobQuestionnaireId, CancellationToken cancellationToken);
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
