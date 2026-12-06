namespace Cantera.Application.Health;

/// <summary>V2-034. One procedure as the queue, the candidate record and the detail read it.</summary>
public sealed record HealthProcedureView(
    Guid Id,
    Guid CandidateId,
    string CandidateName,
    Guid RuleId,
    string RuleName,
    string ProcedureKey,
    string? AlertText,
    string Status,
    string Priority,
    string? Notes,
    Guid? AssignedTo,
    string? AssignedToName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? AttendedAt,
    Guid? AttendedBy,
    string? AttendedByName);

/// <summary>V2-034. One action over a procedure: who, what, the note and when.</summary>
public sealed record HealthProcedureLogView(
    Guid Id,
    string Action,
    string? Note,
    Guid? ActorId,
    string? ActorName,
    DateTimeOffset OccurredAt);

/// <summary>V2-034. The procedure with its consultation log in chronological order.</summary>
public sealed record HealthProcedureDetailView(
    HealthProcedureView Procedure,
    IReadOnlyList<HealthProcedureLogView> Log);

/// <summary>V2-034. Priority, assignee and the note RH leaves while the procedure is open.</summary>
public sealed record HealthProcedureUpdateCommand(
    string? Priority,
    string? Notes,
    Guid? AssignedTo);

/// <summary>
/// V2-034. A rule opens one procedure per candidate when the health record is submitted. RH lists
/// the queue, assigns a responsible, leaves notes and marks the procedure attended once, with the
/// actor and the instant in the consultation log; an attended procedure is not edited again.
/// </summary>
public interface IHealthProcedureDirectory
{
    Task<IReadOnlyList<HealthProcedureView>> ListAsync(
        string? status,
        string? priority,
        Guid? candidateId,
        Guid? ruleId,
        CancellationToken cancellationToken);

    Task<HealthProcedureDetailView> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<HealthProcedureDetailView> UpdateAsync(
        Guid id,
        HealthProcedureUpdateCommand command,
        Guid actorId,
        CancellationToken cancellationToken);

    Task<HealthProcedureDetailView> AttendAsync(
        Guid id,
        string? note,
        Guid actorId,
        CancellationToken cancellationToken);
}

public sealed class ListHealthProceduresHandler(IHealthProcedureDirectory procedures)
{
    public Task<IReadOnlyList<HealthProcedureView>> HandleAsync(
        string? status,
        string? priority,
        Guid? candidateId,
        Guid? ruleId,
        CancellationToken cancellationToken) =>
        procedures.ListAsync(status, priority, candidateId, ruleId, cancellationToken);
}

public sealed class ReadHealthProcedureHandler(IHealthProcedureDirectory procedures)
{
    public Task<HealthProcedureDetailView> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        procedures.GetAsync(id, cancellationToken);
}

public sealed class UpdateHealthProcedureHandler(IHealthProcedureDirectory procedures)
{
    public Task<HealthProcedureDetailView> HandleAsync(
        Guid id,
        HealthProcedureUpdateCommand command,
        Guid actorId,
        CancellationToken cancellationToken) =>
        procedures.UpdateAsync(id, command, actorId, cancellationToken);
}

public sealed class AttendHealthProcedureHandler(IHealthProcedureDirectory procedures)
{
    public Task<HealthProcedureDetailView> HandleAsync(
        Guid id,
        string? note,
        Guid actorId,
        CancellationToken cancellationToken) =>
        procedures.AttendAsync(id, note, actorId, cancellationToken);
}
