namespace Cantera.Application.Exports;

/// <summary>SYS-08. The zip the tenant downloads: three CSVs, the stored files and a manifest.</summary>
public sealed record ExportFile(byte[] Content, string FileName);

public interface ITenantExport
{
    Task<ExportFile> CreateAsync(CancellationToken cancellationToken);
}

public sealed class ExportHandler(ITenantExport export)
{
    public Task<ExportFile> HandleAsync(CancellationToken cancellationToken) =>
        export.CreateAsync(cancellationToken);
}
