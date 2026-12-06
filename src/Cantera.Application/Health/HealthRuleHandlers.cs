namespace Cantera.Application.Health;

/// <summary>V2-031. One rule as the editor and the preview read it.</summary>
public sealed record HealthRuleView(
    Guid Id,
    string Key,
    string Name,
    Guid QuestionId,
    string QuestionText,
    Guid OptionId,
    string OptionLabel,
    string ProcedureKey,
    string Priority,
    string? AlertText,
    bool Active);

public sealed record HealthRuleCommand(
    string? Key,
    string? Name,
    Guid? QuestionId,
    Guid? OptionId,
    string? ProcedureKey,
    string? Priority,
    string? AlertText,
    bool? Active);

/// <summary>V2-031. What a given answer would open, without opening it.</summary>
public sealed record HealthRulePreviewView(
    Guid RuleId,
    string Key,
    string ProcedureKey,
    string Priority,
    string? AlertText);

/// <summary>
/// V2-031. The rules are editable data. The preview answers which procedures an answer would open;
/// the answer submission of V2-033 uses the same match to open them.
/// </summary>
public interface IHealthRuleDirectory
{
    Task<IReadOnlyList<HealthRuleView>> ListAsync(CancellationToken cancellationToken);

    Task<HealthRuleView> CreateAsync(HealthRuleCommand command, CancellationToken cancellationToken);

    Task<HealthRuleView> UpdateAsync(
        Guid id, HealthRuleCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<HealthRulePreviewView>> PreviewAsync(
        Guid questionId, Guid optionId, CancellationToken cancellationToken);
}
