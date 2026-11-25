namespace Cantera.Application.Abstractions;

/// <summary>
/// Binds the tenant resolved for the request. The guard calls it once the token is verified;
/// every adapter reads <see cref="ICurrentTenant"/> afterwards instead of trusting a header.
/// </summary>
public interface ITenantBinder
{
    void Bind(Guid tenantId);
}
