using Cantera.Domain.Common;

namespace Cantera.Application.Org.Employees;

public sealed record RosterRow(
    int Line,
    string EmployeeNumber,
    string FullName,
    string? WorkEmail,
    string PositionCode,
    string? UnitCode,
    string? ManagerNumber,
    string HireDateText);

/// <summary>
/// The roster file as the client's spreadsheet produces it: UTF-8, semicolon separated, with a
/// header that names its columns. The delimiter is a semicolon because the export convention in
/// OPERATIONS.md section 7 is semicolon separated, and a file that Excel opens in one column is
/// a file nobody imports twice.
///
/// The header is validated before anything else happens. A file with an incomplete header is
/// rejected whole, because importing the rows it happens to have would leave a roster that is
/// neither the client's list nor the previous one.
/// </summary>
public static class RosterCsv
{
    public const string EmployeeNumber = "numero_empleado";
    public const string FullName = "nombre_completo";
    public const string WorkEmail = "correo_trabajo";
    public const string PositionCode = "puesto";
    public const string UnitCode = "unidad";
    public const string HireDate = "fecha_ingreso";
    public const string ManagerNumber = "jefe";

    public static readonly IReadOnlyList<string> RequiredColumns = [EmployeeNumber, FullName, PositionCode, HireDate];

    public static readonly IReadOnlyList<string> AllColumns =
        [EmployeeNumber, FullName, WorkEmail, PositionCode, UnitCode, HireDate, ManagerNumber];

    public static IReadOnlyList<RosterRow> Parse(string content)
    {
        var records = ReadRecords(content);

        if (records.Count == 0)
        {
            throw new DomainException(ErrorCodes.CsvHeaderInvalid, "The file is empty: it has no header.", field: "file");
        }

        var header = records[0].Fields
            .Select((name, index) => (Name: name.Trim().TrimStart('\uFEFF').ToLowerInvariant(), index))
            .Where(column => column.Name.Length > 0)
            .ToDictionary(column => column.Name, column => column.index);

        var missing = RequiredColumns.Where(column => !header.ContainsKey(column)).ToList();

        if (missing.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.CsvHeaderInvalid,
                $"The header is missing: {string.Join(", ", missing)}. Expected: {string.Join(";", AllColumns)}.",
                field: "file");
        }

        var rows = new List<RosterRow>(records.Count - 1);

        foreach (var record in records.Skip(1))
        {
            if (record.Fields.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(new RosterRow(
                record.Line,
                Value(record, header, EmployeeNumber),
                Value(record, header, FullName),
                NullIfEmpty(Value(record, header, WorkEmail)),
                Value(record, header, PositionCode),
                NullIfEmpty(Value(record, header, UnitCode)),
                NullIfEmpty(Value(record, header, ManagerNumber)),
                Value(record, header, HireDate)));
        }

        return rows;
    }

    private static string Value(Record record, Dictionary<string, int> header, string column) =>
        header.TryGetValue(column, out var index) && index < record.Fields.Count
            ? record.Fields[index].Trim()
            : string.Empty;

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private readonly record struct Record(int Line, IReadOnlyList<string> Fields);

    /// <summary>
    /// Splits the file into records, honouring double quotes so a name with a semicolon or a
    /// line break inside it stays one field. A quoted field escapes its quote by doubling it.
    /// </summary>
    private static List<Record> ReadRecords(string content)
    {
        var records = new List<Record>();
        var fields = new List<string>();
        var field = new System.Text.StringBuilder();
        var line = 1;
        var recordLine = 1;
        var quoted = false;

        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];

            if (quoted)
            {
                if (character == '"')
                {
                    if (index + 1 < content.Length && content[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        quoted = false;
                    }

                    continue;
                }

                if (character == '\n')
                {
                    line++;
                }

                field.Append(character);
                continue;
            }

            switch (character)
            {
                case '"':
                    quoted = true;
                    break;

                case ';':
                    fields.Add(field.ToString());
                    field.Clear();
                    break;

                case '\r':
                    break;

                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    records.Add(new Record(recordLine, fields.ToArray()));
                    fields.Clear();
                    line++;
                    recordLine = line;
                    break;

                default:
                    field.Append(character);
                    break;
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add(new Record(recordLine, fields.ToArray()));
        }

        return records;
    }
}

