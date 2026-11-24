namespace Cantera.Application.Abstractions;

/// <summary>
/// The tenant of the current request, resolved from the session in T-005 and from
/// the host header in hosted mode (v1.0). Null means no tenant is bound, and the
/// database answers with zero rows instead of every row.
/// </summary>
public interface ICurrentTenant
{
    Guid? TenantId { get; }
}
