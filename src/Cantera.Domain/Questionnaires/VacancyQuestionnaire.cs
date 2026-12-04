namespace Cantera.Domain.Questionnaires;

/// <summary>
/// SCR-05. Which version of which questionnaire a vacancy asks. The version is stored beside the
/// id because editing a questionnaire produces a new version and a vacancy must keep asking what it
/// was published with.
/// </summary>
public sealed class VacancyQuestionnaire
{
    public Guid TenantId { get; set; }

    public Guid VacancyId { get; set; }

    public Guid QuestionnaireId { get; set; }

    public int QuestionnaireVersion { get; set; }
}
