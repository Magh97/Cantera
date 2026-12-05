using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Audit;

/// <summary>
/// The worker has no request behind it: a job's change is the system's, so the actor and the role
/// stay empty and the origin has no address. The correlation id is minted once per scope, which is
/// enough to group the rows of one pass in the log. The API registers its own request-aware context
/// after this one, so the process that serves people never uses this.
/// </summary>
public sealed class SystemAuditContext : IAuditContext
{
    public Guid? ActorId => null;

    public string? ActorRole => null;

    public string CorrelationId { get; } = Guid.NewGuid().ToString("N");

    public string? IpAddress => null;
}
