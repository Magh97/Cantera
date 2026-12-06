namespace Cantera.Application.Health;

/// <summary>V2-035. One read of health data: who, which candidate, why and when.</summary>
public sealed record HealthAccessLogView(
    Guid Id,
    Guid CandidateId,
    string CandidateName,
    Guid? ActorId,
    string? ActorName,
    string Purpose,
    DateTimeOffset OccurredAt);

/// <summary>
/// V2-035. Every read of a health record leaves one row with the actor, the candidate, the purpose
/// and the instant. The log is append-only: there is no update and no delete, and only RH and
/// Administration read it.
/// </summary>
public interface IHealthAccessLogDirectory
{
    Task RecordAsync(
        Guid candidateId,
        Guid? actorId,
        string? purpose,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<HealthAccessLogView>> ListAsync(
        Guid? candidateId,
        CancellationToken cancellationToken);
}

public sealed class ReadHealthAccessLogHandler(IHealthAccessLogDirectory log)
{
    public Task<IReadOnlyList<HealthAccessLogView>> HandleAsync(
        Guid? candidateId,
        CancellationToken cancellationToken) =>
        log.ListAsync(candidateId, cancellationToken);
}
