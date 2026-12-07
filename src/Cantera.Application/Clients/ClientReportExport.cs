using Cantera.Application.Reports;

namespace Cantera.Application.Clients;

public sealed record ClientReportFile(byte[] Content, string FileName, string ContentType);

public interface IClientReportExport
{
    Task<ClientReportFile> ExportAsync(DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken);
}
