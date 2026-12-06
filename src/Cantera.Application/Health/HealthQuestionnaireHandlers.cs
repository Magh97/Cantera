namespace Cantera.Application.Health;

public sealed record HealthOptionView(
    Guid Id,
    string Key,
    string Label,
    short Position,
    bool Active);

public sealed record HealthQuestionView(
    Guid Id,
    string Key,
    string Text,
    string? HelpText,
    string Kind,
    short Position,
    bool Required,
    bool Active,
    IReadOnlyList<HealthOptionView> Options);

public sealed record HealthConditionView(
    Guid Id,
    Guid QuestionId,
    Guid ParentQuestionId,
    Guid ParentOptionId,
    string Effect);

public sealed record HealthQuestionnaireView(
    Guid Id,
    int Version,
    string Status,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<HealthQuestionView> Questions,
    IReadOnlyList<HealthConditionView> Conditions);

public sealed record HealthQuestionCommand(
    string? Key,
    string? Text,
    string? HelpText,
    string? Kind,
    short? Position,
    bool? Required,
    bool? Active);

public sealed record HealthOptionCommand(
    string? Key,
    string? Label,
    short? Position,
    bool? Active);

public sealed record HealthConditionCommand(
    Guid? ParentQuestionId,
    Guid? ParentOptionId,
    string? Effect);

public sealed record HealthAnswerInput(
    Guid QuestionId,
    Guid? OptionId,
    string? TextValue,
    decimal? NumberValue,
    bool? BooleanValue);

public sealed record HealthQuestionState(
    Guid QuestionId, bool Visible, bool Required, bool Answered);

public sealed record HealthResolution(
    IReadOnlyList<HealthQuestionState> Questions,
    IReadOnlyList<Guid> MissingRequired);

/// <summary>
/// V2-030. The editor works on a draft. Publishing retires the previous published version and makes
/// the draft the one the portal asks for; a published version answers 409 to any edit.
/// </summary>
public interface IHealthQuestionnaireDirectory
{
    Task<IReadOnlyList<HealthQuestionnaireView>> ListAsync(CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The published version the portal asks for, or null when the tenant has none.</summary>
    Task<HealthQuestionnaireView?> GetPublishedAsync(CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> CreateDraftAsync(CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> PublishAsync(Guid id, Guid actorId, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> RetireAsync(Guid id, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> AddQuestionAsync(
        Guid questionnaireId, HealthQuestionCommand command, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> UpdateQuestionAsync(
        Guid questionId, HealthQuestionCommand command, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> AddOptionAsync(
        Guid questionId, HealthOptionCommand command, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> UpdateOptionAsync(
        Guid optionId, HealthOptionCommand command, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> AddConditionAsync(
        Guid questionId, HealthConditionCommand command, CancellationToken cancellationToken);

    Task<HealthQuestionnaireView> RemoveConditionAsync(
        Guid conditionId, CancellationToken cancellationToken);

    /// <summary>V2-032. The visibility and requirement of every question for the given answers.</summary>
    Task<HealthResolution> ResolveAsync(
        Guid questionnaireId,
        IReadOnlyList<HealthAnswerInput> answers,
        CancellationToken cancellationToken);
}
