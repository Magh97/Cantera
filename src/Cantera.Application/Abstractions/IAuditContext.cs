namespace Cantera.Application.Abstractions;

/// <summary>
/// Who did the change, in which request. The writer needs an actor and a correlation id, and
/// neither belongs in the signature of every use case: they describe the request, not the rule.
/// </summary>
public interface IAuditContext
{
    Guid? ActorId { get; }

    string? ActorRole { get; }

    string CorrelationId { get; }

    string? IpAddress { get; }
}
