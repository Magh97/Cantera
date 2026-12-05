namespace Cantera.Application.Tenancy;

/// <summary>
/// TEN-07. What a hosted installation needs to create in one call: the tenant, its seed catalogs,
/// its first administrator, its hostname and its storage prefix.
/// </summary>
public sealed record TenantProvisionRequest(
    string Slug,
    string Email,
    string Password,
    string FullName,
    string LegalName,
    string? Host);

public sealed record TenantProvisionResult(
    Guid TenantId,
    string Slug,
    string? Host,
    string StoragePrefix);

public interface ITenantProvisioner
{
    Task<TenantProvisionResult> ProvisionAsync(
        TenantProvisionRequest request,
        CancellationToken cancellationToken);
}
