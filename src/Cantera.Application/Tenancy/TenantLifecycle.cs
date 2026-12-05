namespace Cantera.Application.Tenancy;

/// <summary>TEN-07. The tenant's zip, produced for a platform export instead of an HTTP download.</summary>
public sealed record TenantExportFile(byte[] Content, string FileName);

/// <summary>TEN-07. What a deletion removed, for the platform log.</summary>
public sealed record TenantDeletion(
    Guid TenantId,
    string Slug,
    int RowsDeleted,
    string StoragePrefix,
    string LogPath);

/// <summary>
/// TEN-07. The platform's two tenant operations: export a tenant's data with the same zip the
/// administrator downloads, and delete a tenant with its rows, its host and its storage.
/// </summary>
public interface ITenantLifecycle
{
    Task<TenantExportFile> ExportAsync(string slug, CancellationToken cancellationToken);

    Task<TenantDeletion> DeleteAsync(string slug, string confirmation, CancellationToken cancellationToken);
}
