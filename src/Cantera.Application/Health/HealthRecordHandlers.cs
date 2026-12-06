namespace Cantera.Application.Health;

/// <summary>V2-033. One answer as the screen reads it.</summary>
public sealed record HealthAnswerView(
    Guid QuestionId,
    Guid? OptionId,
    string? TextValue,
    decimal? NumberValue,
    bool? BooleanValue);

/// <summary>V2-033. One question with its answer and the visibility the resolver computed.</summary>
public sealed record PortalHealthQuestionView(
    HealthQuestionView Question,
    HealthAnswerView? Answer,
    bool Visible,
    bool Required);

/// <summary>V2-033. The candidate's health record and the state of its submission.</summary>
public sealed record PortalHealthView(
    Guid? QuestionnaireId,
    int? Version,
    string Status,
    bool Submitted,
    DateTimeOffset? SubmittedAt,
    bool Complete,
    int Answered,
    int Required,
    IReadOnlyList<Guid> MissingRequired,
    IReadOnlyList<HealthConditionView> Conditions,
    IReadOnlyList<PortalHealthQuestionView> Questions);

/// <summary>
/// V2-033. The candidate saves a draft or submits the published questionnaire. Submit validates the
/// required visible questions; a submitted record is read-only until RH reopens it, and RH reads the
/// same view with its own role.
/// </summary>
public interface IHealthRecordDirectory
{
    Task<PortalHealthView> GetAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<PortalHealthView> SaveAsync(
        Guid candidateId,
        IReadOnlyList<HealthAnswerInput> answers,
        bool submit,
        CancellationToken cancellationToken);
}

public sealed class ReadPortalHealthHandler(IHealthRecordDirectory records)
{
    public Task<PortalHealthView> HandleAsync(Guid candidateId, CancellationToken cancellationToken) =>
        records.GetAsync(candidateId, cancellationToken);
}

public sealed class SavePortalHealthHandler(IHealthRecordDirectory records)
{
    public Task<PortalHealthView> HandleAsync(
        Guid candidateId,
        IReadOnlyList<HealthAnswerInput> answers,
        bool submit,
        CancellationToken cancellationToken) =>
        records.SaveAsync(candidateId, answers, submit, cancellationToken);
}

public sealed class ReadCandidateHealthHandler(
    IHealthRecordDirectory records,
    IHealthAccessLogDirectory accessLog)
{
    public async Task<PortalHealthView> HandleAsync(
        Guid candidateId,
        Guid actorId,
        string? purpose,
        CancellationToken cancellationToken)
    {
        var view = await records.GetAsync(candidateId, cancellationToken);
        await accessLog.RecordAsync(candidateId, actorId, purpose, cancellationToken);
        return view;
    }
}
