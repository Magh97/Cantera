namespace Cantera.Application.Storage;

/// <summary>
/// G1. Optional malware scan for uploaded bytes. The storage adapter calls it before writing the
/// file; the default is a no-op and a configured ClamAV adapter fails closed when it cannot answer.
/// </summary>
public interface IUploadScanner
{
    Task ScanAsync(ReadOnlyMemory<byte> content, string originalName, CancellationToken cancellationToken);
}

public sealed class NoOpUploadScanner : IUploadScanner
{
    public Task ScanAsync(ReadOnlyMemory<byte> content, string originalName, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
