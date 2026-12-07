namespace Cantera.Application.Candidates;

/// <summary>V2-060. The finalist of one application and the handshakes already given.</summary>
public sealed record FinalistView(
    Guid Id,
    Guid ApplicationId,
    string Status,
    Guid ProposedBy,
    DateTimeOffset ProposedAt,
    Guid? ConfirmedBy,
    DateTimeOffset? ConfirmedAt,
    Guid? ValidatedBy,
    DateTimeOffset? ValidatedAt,
    Guid? RejectedBy,
    DateTimeOffset? RejectedAt,
    string? RejectionReason);

/// <summary>
/// V2-060. Propose, confirm, validate and reject one finalist. The application can hold only one,
/// and each transition only happens from the state the flow declares.
/// </summary>
public interface IFinalistDirectory
{
    Task<FinalistView?> GetAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<FinalistView> ProposeAsync(
        Guid applicationId, Guid actorId, CancellationToken cancellationToken);

    Task<FinalistView> ConfirmAsync(Guid id, Guid actorId, CancellationToken cancellationToken);

    Task<FinalistView> ValidateAsync(Guid id, Guid actorId, CancellationToken cancellationToken);

    Task<FinalistView> RejectAsync(Guid id, string? reason, Guid actorId, CancellationToken cancellationToken);
}

public sealed class ReadFinalistHandler(IFinalistDirectory finalists)
{
    public Task<FinalistView?> HandleAsync(Guid applicationId, CancellationToken cancellationToken) =>
        finalists.GetAsync(applicationId, cancellationToken);
}

public sealed class ProposeFinalistHandler(IFinalistDirectory finalists)
{
    public Task<FinalistView> HandleAsync(Guid applicationId, Guid actorId, CancellationToken cancellationToken) =>
        finalists.ProposeAsync(applicationId, actorId, cancellationToken);
}

public sealed class ConfirmFinalistHandler(IFinalistDirectory finalists)
{
    public Task<FinalistView> HandleAsync(Guid id, Guid actorId, CancellationToken cancellationToken) =>
        finalists.ConfirmAsync(id, actorId, cancellationToken);
}

public sealed class ValidateFinalistHandler(IFinalistDirectory finalists)
{
    public Task<FinalistView> HandleAsync(Guid id, Guid actorId, CancellationToken cancellationToken) =>
        finalists.ValidateAsync(id, actorId, cancellationToken);
}

public sealed class RejectFinalistHandler(IFinalistDirectory finalists)
{
    public Task<FinalistView> HandleAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken) =>
        finalists.RejectAsync(id, reason, actorId, cancellationToken);
}
