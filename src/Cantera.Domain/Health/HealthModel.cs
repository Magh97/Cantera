namespace Cantera.Domain.Health;

public enum HealthQuestionnaireStatus
{
    Draft,
    Published,
    Retired,
}

public enum HealthQuestionKind
{
    Text,
    SingleChoice,
    Boolean,
    Number,
}

public enum HealthConditionEffect
{
    Visible,
    Required,
}

public enum HealthProcedureStatus
{
    Open,
    Attended,
}

public enum HealthProcedurePriority
{
    Low,
    Medium,
    High,
}

public static class HealthWords
{
    public static string Questionnaire(HealthQuestionnaireStatus status) => status switch
    {
        HealthQuestionnaireStatus.Draft => "draft",
        HealthQuestionnaireStatus.Published => "published",
        _ => "retired",
    };

    public static HealthQuestionnaireStatus Questionnaire(string value) => value switch
    {
        "published" => HealthQuestionnaireStatus.Published,
        "retired" => HealthQuestionnaireStatus.Retired,
        _ => HealthQuestionnaireStatus.Draft,
    };

    public static string Question(HealthQuestionKind kind) => kind switch
    {
        HealthQuestionKind.SingleChoice => "single_choice",
        HealthQuestionKind.Boolean => "boolean",
        HealthQuestionKind.Number => "number",
        _ => "text",
    };

    public static HealthQuestionKind Question(string value) => value switch
    {
        "single_choice" => HealthQuestionKind.SingleChoice,
        "boolean" => HealthQuestionKind.Boolean,
        "number" => HealthQuestionKind.Number,
        _ => HealthQuestionKind.Text,
    };

    public static string Condition(HealthConditionEffect effect) =>
        effect == HealthConditionEffect.Required ? "required" : "visible";

    public static HealthConditionEffect Condition(string value) =>
        value == "required" ? HealthConditionEffect.Required : HealthConditionEffect.Visible;

    public static string Procedure(HealthProcedureStatus status) =>
        status == HealthProcedureStatus.Attended ? "attended" : "open";

    public static HealthProcedureStatus Procedure(string value) =>
        value == "attended" ? HealthProcedureStatus.Attended : HealthProcedureStatus.Open;

    public static string Priority(HealthProcedurePriority priority) => priority switch
    {
        HealthProcedurePriority.High => "high",
        HealthProcedurePriority.Low => "low",
        _ => "medium",
    };

    public static HealthProcedurePriority Priority(string value) => value switch
    {
        "high" => HealthProcedurePriority.High,
        "low" => HealthProcedurePriority.Low,
        _ => HealthProcedurePriority.Medium,
    };
}

/// <summary>
/// V2-029. One published or draft version of the health questionnaire. A published version is not
/// edited; the next change creates the following one, and every answer names the version it answered.
/// </summary>
public sealed class HealthQuestionnaire
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public int Version { get; set; }

    public HealthQuestionnaireStatus Status { get; set; } = HealthQuestionnaireStatus.Draft;

    public DateTimeOffset? PublishedAt { get; set; }

    public Guid? PublishedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>V2-029. One question of a version; the key is stable inside the version.</summary>
public sealed class HealthQuestion
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid QuestionnaireId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public string? HelpText { get; set; }

    public HealthQuestionKind Kind { get; set; } = HealthQuestionKind.Text;

    public short Position { get; set; }

    public bool Required { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>V2-029. One option of a single-choice question; rules point at these rows.</summary>
public sealed class HealthOption
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid QuestionId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public short Position { get; set; }

    public bool Active { get; set; } = true;
}

/// <summary>
/// V2-029. One answer of one candidate to one question of one version. A submitted answer is never
/// edited without the record being reopened; the submitted instant is the response state.
/// </summary>
public sealed class HealthAnswer
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    public Guid QuestionnaireId { get; set; }

    public Guid QuestionId { get; set; }

    public Guid? OptionId { get; set; }

    public string? TextValue { get; set; }

    public decimal? NumberValue { get; set; }

    public bool? BooleanValue { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>V2-029. A subquestion is visible or required only when its parent option was answered.</summary>
public sealed class HealthCondition
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid QuestionId { get; set; }

    public Guid ParentQuestionId { get; set; }

    public Guid ParentOptionId { get; set; }

    public HealthConditionEffect Effect { get; set; } = HealthConditionEffect.Visible;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>V2-029. An answer that opens a procedure, with its priority and the alert RH reads.</summary>
public sealed class HealthRule
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public Guid QuestionId { get; set; }

    public Guid OptionId { get; set; }

    public string ProcedureKey { get; set; } = string.Empty;

    public HealthProcedurePriority Priority { get; set; } = HealthProcedurePriority.Medium;

    public string? AlertText { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>V2-029. One procedure opened for one candidate by one rule; one open row per rule.</summary>
public sealed class HealthProcedure
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    public Guid RuleId { get; set; }

    public HealthProcedureStatus Status { get; set; } = HealthProcedureStatus.Open;

    public HealthProcedurePriority Priority { get; set; } = HealthProcedurePriority.Medium;

    public string? Notes { get; set; }

    public Guid? AssignedTo { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public DateTimeOffset? AttendedAt { get; set; }

    public Guid? AttendedBy { get; set; }
}

/// <summary>V2-029. One action over a procedure, with the actor and the note.</summary>
public sealed class HealthProcedureLog
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ProcedureId { get; set; }

    public Guid? ActorId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? Note { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}

/// <summary>V2-029. Every read of health data: who, which candidate, why and when. Append-only.</summary>
public sealed class HealthAccessLog
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    public Guid? ActorId { get; set; }

    public string Purpose { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }
}
