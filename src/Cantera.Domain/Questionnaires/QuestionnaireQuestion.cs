using System.Text.Json.Nodes;

namespace Cantera.Domain.Questionnaires;

/// <summary>SCR-02. The six types an intake question may have.</summary>
public enum QuestionKind
{
    YesNo,
    SingleChoice,
    MultiChoice,
    Number,
    Date,
    Text,
}

/// <summary>
/// SCR-02 and SCR-03. One question of one version. The code is stable across versions, the order is
/// unique inside the questionnaire, and the two flags are independent: a knockout fails the
/// screening, a red flag only asks a person to look.
/// </summary>
public sealed class QuestionnaireQuestion
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid QuestionnaireId { get; set; }

    public string Code { get; set; } = string.Empty;

    public short OrderNo { get; set; }

    public QuestionKind Kind { get; set; } = QuestionKind.Text;

    public string Prompt { get; set; } = string.Empty;

    public string? Help { get; set; }

    public bool Required { get; set; } = true;

    public bool Knockout { get; set; }

    public bool RedFlag { get; set; }

    /// <summary>The choices of a single or multiple choice question, as a JSON array.</summary>
    public JsonArray Options { get; set; } = [];

    /// <summary>The answer that fails a knockout, marks a red flag or feeds a condition, as JSON.</summary>
    public JsonNode? ExpectedValue { get; set; }
}
