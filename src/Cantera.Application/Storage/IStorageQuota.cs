namespace Cantera.Application.Storage;

/// <summary>
/// NFR-2.4. Before the adapter writes a new blob, the installation checks the tenant's total
/// against its quota. The hash is passed so a duplicate of a file already counted does not
/// charge the tenant twice.
/// </summary>
public interface IStorageQuota
{
    Task EnsureCanStoreAsync(
        long incomingBytes,
        string sha256,
        CancellationToken cancellationToken);
}
