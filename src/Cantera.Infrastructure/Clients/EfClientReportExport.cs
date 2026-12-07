using System.Globalization;
using Cantera.Application.Abstractions;
using Cantera.Application.Clients;
using Cantera.Infrastructure.Persistence;
using ClosedXML.Excel;

namespace Cantera.Infrastructure.Clients;

/// <summary>V2-125. The client report as an XLSX, with the same rows the screen reads.</summary>
public sealed class EfClientReportExport(
    IClientReportDirectory reports,
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit) : IClientReportExport
{
    public async Task<ClientReportFile> ExportAsync(
        DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken)
    {
        var rows = await reports.ReadAsync(from, toDate, cancellationToken);

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Clientes");
        Headers(sheet, "Cliente", "Enviados", "Aceptados", "Rechazados", "Colocaciones", "Pendiente", "Pagado");

        var line = 2;

        foreach (var row in rows)
        {
            sheet.Cell(line, 1).Value = row.OrganizationName;
            sheet.Cell(line, 2).Value = row.Sent;
            sheet.Cell(line, 3).Value = row.Accepted;
            sheet.Cell(line, 4).Value = row.Rejected;
            sheet.Cell(line, 5).Value = row.Placements;
            sheet.Cell(line, 6).Value = row.FeesPending;
            sheet.Cell(line, 7).Value = row.FeesPaid;
            line++;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        await using var transaction = await db.BeginTenantTransactionAsync(
            currentTenant.TenantId
                ?? throw new InvalidOperationException("The client export lives inside a tenant; none is bound."),
            cancellationToken);

        await audit.WriteAsync(
            entity: "report",
            entityId: null,
            action: "clients.export",
            before: null,
            after: new { from, toDate },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ClientReportFile(
            stream.ToArray(),
            $"clientes-{from?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? "inicio"}-{toDate?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? "hoy"}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    private static void Headers(IXLWorksheet sheet, params string[] labels)
    {
        for (var index = 0; index < labels.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = labels[index];
        }
    }
}
