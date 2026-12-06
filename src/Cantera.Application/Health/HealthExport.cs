using System.Globalization;
using ClosedXML.Excel;

namespace Cantera.Application.Health;

/// <summary>V2-037. One answered question as the export writes it.</summary>
public sealed record HealthExportAnswerRow(
    Guid CandidateId,
    string CandidateName,
    string QuestionText,
    string Answer);

/// <summary>V2-037. One procedure as the export writes it, with the same filters as the dashboard.</summary>
public sealed record HealthExportProcedureRow(
    Guid Id,
    string CandidateName,
    string RuleName,
    string ProcedureKey,
    string Priority,
    string Status,
    DateTimeOffset OpenedAt,
    DateTimeOffset? AttendedAt,
    string? AssignedToName,
    string? Notes);

/// <summary>V2-037. The dashboard snapshot plus the two detail sheets it summarizes.</summary>
public sealed record HealthExportData(
    HealthDashboardView Dashboard,
    IReadOnlyList<HealthExportAnswerRow> Answers,
    IReadOnlyList<HealthExportProcedureRow> Procedures);

public sealed record HealthReportFile(byte[] Content, string FileName, string ContentType);

/// <summary>
/// V2-037. The workbook repeats the dashboard figures in Progreso and Distribución and adds the two
/// detail sheets, Respuestas and Procedimientos, built with the dashboard filters. Every export
/// leaves an audit entry with the filters and the row counts.
/// </summary>
public interface IHealthExportDirectory
{
    Task<HealthReportFile> ExportAsync(
        string? status,
        Guid? ruleId,
        CancellationToken cancellationToken);
}

public sealed class ExportHealthHandler(IHealthExportDirectory exports)
{
    public Task<HealthReportFile> HandleAsync(
        string? status,
        Guid? ruleId,
        CancellationToken cancellationToken) =>
        exports.ExportAsync(status, ruleId, cancellationToken);
}

public static class HealthExportWorkbook
{
    public static byte[] Build(HealthExportData data)
    {
        using var workbook = new XLWorkbook();

        Progress(workbook.AddWorksheet("Progreso"), data.Dashboard.Candidates);
        Answers(workbook.AddWorksheet("Respuestas"), data.Answers);
        Procedures(workbook.AddWorksheet("Procedimientos"), data.Procedures);
        Distribution(workbook.AddWorksheet("Distribución"), data.Dashboard.Questions);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Progress(IXLWorksheet sheet, IReadOnlyList<HealthDashboardCandidateView> rows)
    {
        Headers(
            sheet,
            "Candidato",
            "Estado",
            "Contestadas",
            "Obligatorias",
            "Faltantes",
            "Completo",
            "Abiertos",
            "Atendidos");

        var line = 2;

        foreach (var row in rows)
        {
            sheet.Cell(line, 1).Value = row.CandidateName;
            sheet.Cell(line, 2).Value = row.Status == "submitted" ? "Enviado" : "Borrador";
            sheet.Cell(line, 3).Value = row.Answered;
            sheet.Cell(line, 4).Value = row.Required;
            sheet.Cell(line, 5).Value = row.Missing;
            sheet.Cell(line, 6).Value = row.Complete ? "Sí" : "No";
            sheet.Cell(line, 7).Value = row.OpenProcedures;
            sheet.Cell(line, 8).Value = row.AttendedProcedures;
            line++;
        }

        Fit(sheet);
    }

    private static void Answers(IXLWorksheet sheet, IReadOnlyList<HealthExportAnswerRow> rows)
    {
        Headers(sheet, "Candidato", "Pregunta", "Respuesta");

        var line = 2;

        foreach (var row in rows)
        {
            sheet.Cell(line, 1).Value = row.CandidateName;
            sheet.Cell(line, 2).Value = row.QuestionText;
            sheet.Cell(line, 3).Value = row.Answer;
            line++;
        }

        Fit(sheet);
    }

    private static void Procedures(IXLWorksheet sheet, IReadOnlyList<HealthExportProcedureRow> rows)
    {
        Headers(
            sheet,
            "Candidato",
            "Regla",
            "Procedimiento",
            "Prioridad",
            "Estado",
            "Abierto",
            "Atendido",
            "Responsable",
            "Notas");

        var line = 2;

        foreach (var row in rows)
        {
            sheet.Cell(line, 1).Value = row.CandidateName;
            sheet.Cell(line, 2).Value = row.RuleName;
            sheet.Cell(line, 3).Value = row.ProcedureKey;
            sheet.Cell(line, 4).Value = Priority(row.Priority);
            sheet.Cell(line, 5).Value = row.Status == "attended" ? "Atendido" : "Pendiente";
            sheet.Cell(line, 6).Value = Moment(row.OpenedAt);
            sheet.Cell(line, 7).Value = row.AttendedAt is { } attended ? Moment(attended) : string.Empty;
            sheet.Cell(line, 8).Value = row.AssignedToName ?? string.Empty;
            sheet.Cell(line, 9).Value = row.Notes ?? string.Empty;
            line++;
        }

        Fit(sheet);
    }

    private static void Distribution(IXLWorksheet sheet, IReadOnlyList<HealthDashboardQuestionView> rows)
    {
        Headers(sheet, "Pregunta", "Opción", "Total");

        var line = 2;

        foreach (var question in rows)
        {
            foreach (var option in question.Distribution)
            {
                sheet.Cell(line, 1).Value = question.Text;
                sheet.Cell(line, 2).Value = option.Label;
                sheet.Cell(line, 3).Value = option.Count;
                line++;
            }
        }

        Fit(sheet);
    }

    private static void Headers(IXLWorksheet sheet, params string[] names)
    {
        for (var index = 0; index < names.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = names[index];
        }

        sheet.Range(1, 1, 1, names.Length).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
    }

    private static void Fit(IXLWorksheet sheet)
    {
        sheet.Columns().AdjustToContents();
        sheet.RangeUsed()?.SetAutoFilter();
    }

    private static string Priority(string value) => value switch
    {
        "high" => "Alta",
        "low" => "Baja",
        _ => "Media",
    };

    private static string Moment(DateTimeOffset value) => value.ToString(
        "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
