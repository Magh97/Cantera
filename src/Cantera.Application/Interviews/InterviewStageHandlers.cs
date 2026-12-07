namespace Cantera.Application.Interviews;

/// <summary>V2-055. One stage of a job profile, or one of the global defaults when it has none.</summary>
public sealed record InterviewStageView(
    Guid? Id,
    string Key,
    string Name,
    short Position,
    short EvaluatorLevel,
    bool Required,
    bool Active,
    bool Configured);

public sealed record InterviewStageCommand(
    string? Key,
    string? Name,
    short? Position,
    short? EvaluatorLevel,
    bool? Required,
    bool? Active);

/// <summary>
/// V2-055. The interview stages of one template. A template with its own rows answers them; a
/// template without configuration answers the global catalog marked as not configured.
/// </summary>
public interface IInterviewStageDirectory
{
    Task<IReadOnlyList<InterviewStageView>> ListAsync(Guid templateId, CancellationToken cancellationToken);

    Task<InterviewStageView> CreateAsync(
        Guid templateId, InterviewStageCommand command, CancellationToken cancellationToken);

    Task<InterviewStageView> UpdateAsync(
        Guid id, InterviewStageCommand command, CancellationToken cancellationToken);

    Task<InterviewStageView> DeactivateAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class ListInterviewStagesHandler(IInterviewStageDirectory directory)
{
    public Task<IReadOnlyList<InterviewStageView>> HandleAsync(
        Guid templateId, CancellationToken cancellationToken) =>
        directory.ListAsync(templateId, cancellationToken);
}

public sealed class CreateInterviewStageHandler(IInterviewStageDirectory directory)
{
    public Task<InterviewStageView> HandleAsync(
        Guid templateId, InterviewStageCommand command, CancellationToken cancellationToken) =>
        directory.CreateAsync(templateId, command, cancellationToken);
}

public sealed class UpdateInterviewStageHandler(IInterviewStageDirectory directory)
{
    public Task<InterviewStageView> HandleAsync(
        Guid id, InterviewStageCommand command, CancellationToken cancellationToken) =>
        directory.UpdateAsync(id, command, cancellationToken);
}

public sealed class DeactivateInterviewStageHandler(IInterviewStageDirectory directory)
{
    public Task<InterviewStageView> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        directory.DeactivateAsync(id, cancellationToken);
}
