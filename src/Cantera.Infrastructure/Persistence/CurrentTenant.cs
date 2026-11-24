using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Persistence;

/// <summary>
/// Holds the tenant resolved for the current scope. T-005 sets it from the session;
/// in hosted mode (v1.0) it comes from the host header. Before it is set the value
/// is null, and the database returns no rows rather than every row.
/// </summary>
public sealed class CurrentTenant : ICurrentTenant
{
    public Guid? TenantId { get; private set; }

    public void Bind(Guid tenantId) => TenantId = tenantId;
}
