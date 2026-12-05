using Cantera.Application.Tenancy;

namespace Cantera.Infrastructure.Tenancy;

/// <summary>
/// The default context when nothing serves HTTP: a scheduled job or a test that builds the
/// container directly. A null host makes the resolver use the on-premise <c>Tenant:Slug</c>; the API
/// registers its request-aware context after this one, so the process that serves people never uses it.
/// </summary>
public sealed class HostlessTenantContext : ITenantContext
{
    public string? Host => null;
}
