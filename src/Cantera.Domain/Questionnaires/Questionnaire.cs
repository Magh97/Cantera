namespace Cantera.Domain.Questionnaires;

/// <summary>SCR-01 and SCR-04. A general questionnaire belongs to the tenant; a job one belongs to a template.</summary>
public enum QuestionnaireScope
{
    General,
    Job,
}

/// <summary>
/// SCR-01. A named set of questions with a version. Exactly one general version is active at a time,
/// and the version is what an application keeps pointing at after the questionnaire is edited.
/// </summary>
public sealed class Questionnaire
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public QuestionnaireScope Scope { get; set; } = QuestionnaireScope.General;

    public Guid? JobTemplateId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Version { get; set; } = 1;

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }
}
