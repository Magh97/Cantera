using Cantera.Application.Abstractions;
using Cantera.Application.Reports;
using Cantera.Infrastructure.Persistence;
using ClosedXML.Excel;

namespace Cantera.Infrastructure.Reports;

/// <summary>V2-098. The workbook repeats the dashboard tables and leaves an audit entry with its period.</summary>
public sealed class EfTimeMetricsExport(
    ITimeMetricsDirectory metrics,
    IAuditWriter audit,
    CanteraDbContext db,
    ICurrentTenant currentTenant) : ITimeMetricsExport
{
    private const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<TimeMetricsReportFile> ExportAsync(
        ReportRange range,
        Guid? organizationId,
        Guid? recruiterId,
        CancellationToken cancellationToken)
    {
        var report = await metrics.ReadAsync(range, organizationId, recruiterId, cancellationToken);

        using var workbook = new XLWorkbook();

        var summary = workbook.AddWorksheet("Resumen");
        summary.Cell(1, 1).Value = "Indicador";
        summary.Cell(1, 2).Value = "Valor";
        summary.Cell(2, 1).Value = "Respuesta promedio (días hábiles)";
        summary.Cell(2, 2).Value = report.Response.AverageDays;
        summary.Cell(3, 1).Value = "Respuesta mediana (días)";
        summary.Cell(3, 2).Value = report.Response.MedianDays;
        summary.Cell(4, 1).Value = "Time to fill promedio (días)";
        summary.Cell(4, 2).Value = report.TimeToFill.AverageDays;
        summary.Cell(5, 1).Value = "Contrataciones";
        summary.Cell(5, 2).Value = report.TimeToFill.Hires;

        var aging = workbook.AddWorksheet("Aging");
        StageHeaders(aging);
        WriteStages(aging, report.Aging);

        var stages = workbook.AddWorksheet("Etapas");
        StageHeaders(stages);
        WriteStages(stages, report.Stages);

        var recruiters = workbook.AddWorksheet("Reclutadores");
        Headers(recruiters, "Reclutador", "Salidas", "En objetivo", "Vencidas");
        var line = 2;

        foreach (var row in report.Recruiters)
        {
            recruiters.Cell(line, 1).Value = row.RecruiterName;
            recruiters.Cell(line, 2).Value = row.Exits;
            recruiters.Cell(line, 3).Value = row.WithinSla;
            recruiters.Cell(line, 4).Value = row.Overdue;
            line++;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        await using var transaction = await db.BeginTenantTransactionAsync(
            currentTenant.TenantId
                ?? throw new InvalidOperationException("The time export lives inside a tenant; none is bound."),
            cancellationToken);

        await audit.WriteAsync(
            entity: "report",
            entityId: null,
            action: "time-metrics.export",
            before: null,
            after: new { from = range.From, to = range.To, organizationId, recruiterId },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new TimeMetricsReportFile(
            stream.ToArray(),
            $"tiempos-{range.From:yyyyMMdd}-{range.To:yyyyMMdd}.xlsx",
            ContentType);
    }

    private static void StageHeaders(IXLWorksheet sheet) =>
        Headers(sheet, "Etapa", "Cantidad", "Promedio", "Mediana", "En objetivo", "Vencidas", "Objetivo");

    private static void WriteStages(IXLWorksheet sheet, IReadOnlyList<StageTimeRow> rows)
    {
        var line = 2;

        foreach (var row in rows)
        {
            sheet.Cell(line, 1).Value = row.StageName;
            sheet.Cell(line, 2).Value = row.Count;
            sheet.Cell(line, 3).Value = row.AverageDays;
            sheet.Cell(line, 4).Value = row.MedianDays;
            sheet.Cell(line, 5).Value = row.WithinSla;
            sheet.Cell(line, 6).Value = row.Overdue;
            sheet.Cell(line, 7).Value = row.SlaDays;
            line++;
        }
    }

    private static void Headers(IXLWorksheet sheet, params string[] labels)
    {
        for (var index = 0; index < labels.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = labels[index];
        }
    }
}
