using Cantera.Application.Tenancy;

namespace Cantera.Api.Security;

/// <summary>TEN-07. The host the request arrived on, without a port and lowercased by the resolver.</summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    public string? Host => accessor.HttpContext?.Request.Host.Host;
}
