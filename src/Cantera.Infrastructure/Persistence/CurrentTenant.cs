using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Persistence;

/// <summary>
/// Holds the tenant resolved for the current scope. T-007's guard binds it from the signed
/// token; sign-in binds it from the installation slug. Before either runs the value is null,
/// and the database returns no rows rather than every row.
/// </summary>
public sealed class CurrentTenant : ICurrentTenant, ITenantBinder
{
    public Guid? TenantId { get; private set; }

    public void Bind(Guid tenantId) => TenantId = tenantId;
}
