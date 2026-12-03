using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Org;

namespace Cantera.Application.Org.Employees;

/// <summary>
/// One row's outcome. <c>Detail</c> carries the data the sentence needs — the position code, the
/// number that repeats — so the screen can say it in Spanish without reading English prose.
/// </summary>
public sealed record ImportRowResult(int Line, string EmployeeNumber, string Status, string? Code, string? Message, string? Detail = null);

public sealed record ImportResult(bool Preview, int Created, int Updated, int Rejected, IReadOnlyList<ImportRowResult> Rows);

/// <summary>
/// ORG-12. Creates or updates by employee number, reports every row and writes nothing when the
/// header is wrong. The header is checked by <see cref="RosterCsv"/> before this runs, so a file
/// the client edited badly cannot leave half a roster behind.
///
/// A preview runs the same resolution and the same validation and simply does not persist, which
/// is what makes the preview worth trusting: it is not a different code path guessing what the
/// import would do.
/// </summary>
public sealed class ImportRosterHandler(
    IEmployeeDirectory employees,
    IPositionDirectory positions,
    IUnitDirectory units,
    ICurrentTenant currentTenant)
{
    private const int MaxRows = 5_000;

    public async Task<ImportResult> HandleAsync(string content, bool preview, CancellationToken cancellationToken)
    {
        var rows = RosterCsv.Parse(content);

        if (rows.Count > MaxRows)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The file has {rows.Count} rows; the limit is {MaxRows}. Split it and import in parts.",
                field: "file");
        }

        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An import runs inside a tenant; none is bound.");

        var positionsByCode = (await positions.ListAsync(active: null, cancellationToken))
            .ToDictionary(position => position.Code, StringComparer.OrdinalIgnoreCase);
        var unitsByCode = (await units.ListAsync(active: null, cancellationToken))
            .ToDictionary(unit => unit.Code, StringComparer.OrdinalIgnoreCase);
        var managersByNumber = new Dictionary<string, Employee?>(StringComparer.OrdinalIgnoreCase);

        var results = new List<ImportRowResult>(rows.Count);
        var seenNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var filled = new HashSet<Guid>();
        var created = 0;
        var updated = 0;

        foreach (var row in rows)
        {
            var outcome = await ImportRowAsync(row, tenantId, positionsByCode, unitsByCode, managersByNumber, seenNumbers, filled, preview, cancellationToken);

            switch (outcome.Status)
            {
                case "created": created++; break;
                case "updated": updated++; break;
            }

            results.Add(outcome);
        }

        return new ImportResult(preview, created, updated, results.Count(result => result.Status == "rejected"), results);
    }

    private async Task<ImportRowResult> ImportRowAsync(
        RosterRow row,
        Guid tenantId,
        Dictionary<string, Position> positionsByCode,
        Dictionary<string, OrgUnit> unitsByCode,
        Dictionary<string, Employee?> managersByNumber,
        HashSet<string> seenNumbers,
        HashSet<Guid> filled,
        bool preview,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!seenNumbers.Add(row.EmployeeNumber))
            {
                return Reject(row, ErrorCodes.ValidationFailed, "The number appears twice in the file.");
            }

            if (!DateOnly.TryParse(row.HireDateText, out var hireDate) &&
                !DateOnly.TryParseExact(row.HireDateText, "dd/MM/yyyy", out hireDate))
            {
                return Reject(row, ErrorCodes.ValidationFailed, "The hire date is not a date (yyyy-MM-dd or dd/MM/yyyy).", row.HireDateText);
            }

            if (!positionsByCode.TryGetValue(row.PositionCode, out var position))
            {
                return Reject(row, ErrorCodes.NotFound, "There is no position with that code.", row.PositionCode);
            }

            if (row.UnitCode is { } unitCode)
            {
                if (!unitsByCode.TryGetValue(unitCode, out var unit))
                {
                    return Reject(row, ErrorCodes.NotFound, "There is no unit with that code.", unitCode);
                }

                if (unit.Id != position.UnitId)
                {
                    return Reject(row, ErrorCodes.ValidationFailed, "The unit is not the one the position belongs to.", unitCode);
                }
            }

            Employee? manager = null;
            if (row.ManagerNumber is { } managerNumber)
            {
                if (!managersByNumber.TryGetValue(managerNumber, out manager))
                {
                    manager = await employees.FindByNumberAsync(managerNumber, cancellationToken);
                    managersByNumber[managerNumber] = manager;
                }

                if (manager is null)
                {
                    return Reject(row, ErrorCodes.NotFound, "There is no employee with that number.", managerNumber);
                }
            }

            var existing = await employees.FindByNumberAsync(row.EmployeeNumber, cancellationToken);

            if (existing is null)
            {
                if (position.SingleHeadcount &&
                    (filled.Contains(position.Id) ||
                     await employees.CountActiveInPositionAsync(position.Id, null, cancellationToken) > 0))
                {
                    return Reject(row, ErrorCodes.PositionOccupied, "The position already has an active holder.", row.PositionCode);
                }

                var employee = new Employee { TenantId = tenantId };
                employee.Register(row.EmployeeNumber, row.FullName, row.WorkEmail, hireDate);
                employee.AssignTo(position.Id, position.UnitId);
                employee.AssignManager(manager?.Id);

                if (!preview)
                {
                    await employees.AddAsync(employee, cancellationToken);
                }

                if (position.SingleHeadcount)
                {
                    // The file fills the chair as it goes, so a preview predicts the run: two rows in
                    // one single-headcount position cannot both claim it, and nothing is written yet.
                    filled.Add(position.Id);
                }

                return new ImportRowResult(row.Line, row.EmployeeNumber, "created", null, null);
            }

            existing.UpdateContact(row.FullName, row.WorkEmail);

            if (existing.PositionId != position.Id)
            {
                if (position.SingleHeadcount &&
                    (filled.Contains(position.Id) ||
                     await employees.CountActiveInPositionAsync(position.Id, existing.Id, cancellationToken) > 0))
                {
                    return Reject(row, ErrorCodes.PositionOccupied, "The position already has an active holder.", row.PositionCode);
                }

                var left = existing.PositionId;
                existing.AssignTo(position.Id, position.UnitId);

                if (position.SingleHeadcount)
                {
                    filled.Add(position.Id);
                }

                // The chair this employee leaves is free for a later row of the same file.
                filled.Remove(left);
            }

            existing.AssignManager(manager?.Id);

            if (!preview)
            {
                await employees.UpdateAsync(existing, cancellationToken);
            }

            return new ImportRowResult(row.Line, row.EmployeeNumber, "updated", null, null);
        }
        catch (DomainException refusal)
        {
            return Reject(row, refusal.Code, refusal.Message);
        }
    }

    private static ImportRowResult Reject(RosterRow row, string code, string message, string? detail = null) =>
        new(row.Line, row.EmployeeNumber, "rejected", code, message, detail);
}


