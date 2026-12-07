namespace Cantera.Application.Reports;

/// <summary>V2-098. The XLSX of the time dashboard, built from the same figures the screen reads.</summary>
public sealed record TimeMetricsReportFile(byte[] Content, string FileName, string ContentType);

public interface ITimeMetricsExport
{
    Task<TimeMetricsReportFile> ExportAsync(
        ReportRange range,
        Guid? organizationId,
        Guid? recruiterId,
        CancellationToken cancellationToken);
}
