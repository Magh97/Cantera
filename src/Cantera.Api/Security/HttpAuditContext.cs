using Cantera.Api.Security;
using Cantera.Application.Abstractions;
using Cantera.Domain.Iam;

namespace Cantera.Api.Security;

/// <summary>
/// The request as the audit writer needs to see it: who acted, with which role, from where and
/// under which correlation id. The guard already resolved the account, so this reads it instead
/// of querying the database a second time.
/// </summary>
public sealed class HttpAuditContext(CurrentSession session, IHttpContextAccessor accessor) : IAuditContext
{
    public Guid? ActorId => session.User?.Id;

    public string? ActorRole => session.User?.Roles is { Count: > 0 } roles
        ? string.Join(',', roles.Order(StringComparer.Ordinal))
        : null;

    public string CorrelationId => accessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
