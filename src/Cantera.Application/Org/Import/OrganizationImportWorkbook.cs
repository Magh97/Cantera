using Cantera.Domain.Common;
using ClosedXML.Excel;

namespace Cantera.Application.Org.Import;

public sealed record UnitImportRow(
    int Line,
    string Code,
    string Name,
    string? Kind,
    string? ParentCode,
    string? ManagerNumber,
    bool Active);

public sealed record PositionImportRow(
    int Line,
    string Code,
    string Title,
    string UnitCode,
    string? ParentPositionCode,
    int Headcount);

public sealed record EmployeeImportRow(
    int Line,
    string EmployeeNumber,
    string FullName,
    string? WorkEmail,
    string PositionCode,
    string? ManagerNumber,
    DateOnly HireDate,
    bool Active);

public sealed record AccessImportRow(
    int Line,
    string Email,
    string RoleKey,
    string? UnitCode,
    bool Active);

public sealed record OrganizationImportPlan(
    IReadOnlyList<UnitImportRow> Units,
    IReadOnlyList<PositionImportRow> Positions,
    IReadOnlyList<EmployeeImportRow> Employees,
    IReadOnlyList<AccessImportRow> Accesses);

/// <summary>
/// V2-004. The workbook is one organization: Unidades, Puestos and Empleados. The parser validates
/// headers and types and keeps the row number so a refusal points at the cell the person can fix.
/// An absent sheet is an empty list; a present sheet with a missing header is a refusal.
/// </summary>
public static class OrganizationImportWorkbook
{
    public static OrganizationImportPlan Parse(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);

        return new OrganizationImportPlan(
            Units(Sheet(workbook, "Unidades", ["codigo", "nombre", "tipo", "codigo_padre", "encargado_num_empleado", "activo"])),
            Positions(Sheet(workbook, "Puestos", ["codigo", "titulo", "unidad_codigo", "puesto_padre_codigo", "headcount"])),
            Employees(Sheet(workbook, "Empleados", ["num_empleado", "nombre", "correo", "puesto_codigo", "jefe_num_empleado", "fecha_alta", "activo"])),
            Accesses(Sheet(workbook, "Accesos", ["correo", "rol", "unidad_codigo", "activo"])));
    }

    private static List<UnitImportRow> Units(IXLWorksheet? sheet)
    {
        if (sheet is null)
        {
            return [];
        }

        var rows = new List<UnitImportRow>();

        foreach (var (line, row) in DataRows(sheet))
        {
            var code = Text(row, "codigo");
            var name = Text(row, "nombre");

            if (code.Length == 0 && name.Length == 0)
            {
                continue;
            }

            rows.Add(new UnitImportRow(
                line,
                code,
                name,
                Optional(row, "tipo"),
                Optional(row, "codigo_padre"),
                Optional(row, "encargado_num_empleado"),
                Flag(row, "activo", line)));
        }

        return rows;
    }

    private static List<PositionImportRow> Positions(IXLWorksheet? sheet)
    {
        if (sheet is null)
        {
            return [];
        }

        var rows = new List<PositionImportRow>();

        foreach (var (line, row) in DataRows(sheet))
        {
            var code = Text(row, "codigo");
            var title = Text(row, "titulo");

            if (code.Length == 0 && title.Length == 0)
            {
                continue;
            }

            rows.Add(new PositionImportRow(
                line,
                code,
                title,
                Text(row, "unidad_codigo"),
                Optional(row, "puesto_padre_codigo"),
                Number(row, "headcount", line) ?? 1));
        }

        return rows;
    }

    private static List<EmployeeImportRow> Employees(IXLWorksheet? sheet)
    {
        if (sheet is null)
        {
            return [];
        }

        var rows = new List<EmployeeImportRow>();

        foreach (var (line, row) in DataRows(sheet))
        {
            var number = Text(row, "num_empleado");
            var name = Text(row, "nombre");

            if (number.Length == 0 && name.Length == 0)
            {
                continue;
            }

            rows.Add(new EmployeeImportRow(
                line,
                number,
                name,
                Optional(row, "correo"),
                Text(row, "puesto_codigo"),
                Optional(row, "jefe_num_empleado"),
                Date(row, "fecha_alta", line),
                Flag(row, "activo", line)));
        }

        return rows;
    }

    private static List<AccessImportRow> Accesses(IXLWorksheet? sheet)
    {
        if (sheet is null)
        {
            return [];
        }

        var rows = new List<AccessImportRow>();

        foreach (var (line, row) in DataRows(sheet))
        {
            var email = Text(row, "correo");
            var role = Text(row, "rol");

            if (email.Length == 0 && role.Length == 0)
            {
                continue;
            }

            rows.Add(new AccessImportRow(
                line,
                email,
                role,
                Optional(row, "unidad_codigo"),
                Flag(row, "activo", line)));
        }

        return rows;
    }

    private static IXLWorksheet? Sheet(
        XLWorkbook workbook,
        string name,
        IReadOnlyList<string> headers)
    {
        var sheet = workbook.Worksheets
            .FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

        if (sheet is null)
        {
            return null;
        }

        var columns = sheet.Row(1).CellsUsed()
            .ToDictionary(
                cell => Normalize(cell.GetString()),
                cell => cell.Address.ColumnNumber,
                StringComparer.Ordinal);

        var missing = headers
            .Where(header => !columns.ContainsKey(header))
            .ToArray();

        if (missing.Length > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The sheet '{name}' is missing the header(s): {string.Join(", ", missing)}.",
                field: "file");
        }

        return sheet;
    }

    private static IEnumerable<(int Line, Dictionary<string, IXLCell> Row)> DataRows(IXLWorksheet sheet)
    {
        var headers = sheet.Row(1).CellsUsed()
            .ToDictionary(
                cell => Normalize(cell.GetString()),
                cell => cell.Address.ColumnNumber,
                StringComparer.Ordinal);

        foreach (var row in sheet.RowsUsed().Skip(1))
        {
            var cells = headers.ToDictionary(
                pair => pair.Key,
                pair => row.Cell(pair.Value),
                StringComparer.Ordinal);

            if (cells.Values.All(cell => string.IsNullOrWhiteSpace(cell.GetFormattedString())))
            {
                continue;
            }

            yield return (row.RowNumber(), cells);
        }
    }

    private static string Text(Dictionary<string, IXLCell> row, string header) =>
        Optional(row, header) ?? string.Empty;

    private static string? Optional(Dictionary<string, IXLCell> row, string header)
    {
        if (!row.TryGetValue(header, out var cell))
        {
            return null;
        }

        var value = cell.GetFormattedString().Trim();
        return value.Length == 0 ? null : value;
    }

    private static bool Flag(Dictionary<string, IXLCell> row, string header, int line)
    {
        var value = Optional(row, header);

        if (value is null)
        {
            return true;
        }

        if (bool.TryParse(value, out var parsed))
        {
            return parsed;
        }

        if (value is "1" or "sí" or "si" or "Sí" or "Si")
        {
            return true;
        }

        if (value is "0" or "no" or "No")
        {
            return false;
        }

        throw new DomainException(
            ErrorCodes.ValidationFailed,
            $"Row {line}: '{header}' is true or false.",
            field: "file");
    }

    private static int? Number(Dictionary<string, IXLCell> row, string header, int line)
    {
        var value = Optional(row, header);

        if (value is null)
        {
            return null;
        }

        if (int.TryParse(value, out var parsed))
        {
            return parsed;
        }

        throw new DomainException(
            ErrorCodes.ValidationFailed,
            $"Row {line}: '{header}' is a whole number.",
            field: "file");
    }

    private static DateOnly Date(Dictionary<string, IXLCell> row, string header, int line)
    {
        if (!row.TryGetValue(header, out var cell))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, $"Row {line}: '{header}' is missing.", field: "file");
        }

        if (cell.DataType == XLDataType.DateTime)
        {
            return DateOnly.FromDateTime(cell.GetDateTime());
        }

        var value = cell.GetFormattedString().Trim();

        if (DateOnly.TryParse(value, out var parsed)
            || DateOnly.TryParseExact(value, "dd/MM/yyyy", out parsed))
        {
            return parsed;
        }

        throw new DomainException(
            ErrorCodes.ValidationFailed,
            $"Row {line}: '{header}' is a date (yyyy-MM-dd or dd/MM/yyyy).",
            field: "file");
    }

    private static string Normalize(string value) =>
        value.Trim().ToLowerInvariant();
}
