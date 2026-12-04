using System.Text.Json.Nodes;

namespace Cantera.Domain.Questionnaires;

/// <summary>SCR-03. The seven operators a condition may use.</summary>
public enum ConditionOperator
{
    Equals,
    NotEquals,
    In,
    IsTrue,
    IsFalse,
    GreaterThan,
    LessThan,
}

/// <summary>
/// SCR-03. One question is shown only when its parent's answer satisfies the operator and value.
/// A question has at most one condition, and a condition cannot refer to its own question: a
/// question waiting for itself would never be shown.
/// </summary>
public sealed class QuestionnaireCondition
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    /// <summary>The dependent question. Unique: one condition per question.</summary>
    public Guid QuestionId { get; set; }

    public Guid DependsOnQuestionId { get; set; }

    public ConditionOperator Operator { get; set; } = ConditionOperator.Equals;

    public JsonNode? Value { get; set; }
}
