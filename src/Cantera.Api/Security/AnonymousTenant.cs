using Cantera.Application.Abstractions;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;

namespace Cantera.Api.Security;

/// <summary>
/// IAM-08. The directory endpoints are anonymous, so the guard does not run: this resolves the host
/// tenant, refuses an unknown host and binds the tenant before the handler reads its settings or
/// writes its state.
/// </summary>
public sealed class AnonymousTenant(
    ITenantResolver resolver,
    ITenantContext context,
    ITenantBinder binder)
{
    public async Task<TenantIdentity> RequireAsync(CancellationToken cancellationToken)
    {
        var tenant = await resolver.ResolveAsync(context.Host, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.TenantNotFound, "This host is not configured for a tenant.");

        binder.Bind(tenant.Id);
        return tenant;
    }
}
