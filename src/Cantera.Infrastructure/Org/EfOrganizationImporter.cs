using Cantera.Application.Abstractions;
using Cantera.Application.Org.Import;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// V2-004. One organization per workbook. Every row is validated before the first write, and the
/// writes share one transaction: a file with one bad row leaves the tree exactly as it was. The
/// preview runs the same validation and counts, and stops before the write block.
/// </summary>
public sealed class EfOrganizationImporter(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit) : IOrganizationImporter
{
    public async Task<OrganizationImportResult> ImportAsync(
        Guid organizationId,
        OrganizationImportPlan plan,
        bool preview,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An import runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var units = await db.OrgUnits.ToListAsync(cancellationToken);
        var positions = await db.Positions.ToListAsync(cancellationToken);
        var employees = await db.Employees.ToListAsync(cancellationToken);

        var unitsByCode = units.ToDictionary(unit => unit.Code, StringComparer.OrdinalIgnoreCase);
        var positionsByCode = positions.ToDictionary(position => position.Code, StringComparer.OrdinalIgnoreCase);
        var employeesByNumber = employees.ToDictionary(employee => employee.EmployeeNumber, StringComparer.OrdinalIgnoreCase);
        var emails = employees
            .Where(employee => employee.WorkEmail is { Length: > 0 })
            .Select(employee => employee.WorkEmail!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var results = new List<OrganizationImportRowResult>();
        var errors = 0;
        var created = 0;
        var updated = 0;

        var unitObjects = new Dictionary<string, OrgUnit>(StringComparer.OrdinalIgnoreCase);
        var unitParents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var unitManagers = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var newUnits = new List<OrgUnit>();
        var planUnitCodes = plan.Units
            .Select(row => row.Code.Trim())
            .Where(code => code.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var planEmployeeNumbers = plan.Employees
            .Select(row => row.EmployeeNumber.Trim())
            .Where(number => number.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seenUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in plan.Units)
        {
            try
            {
                var code = row.Code.Trim();

                if (!seenUnits.Add(code))
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The unit code appears twice in the file.", field: "codigo");
                }

                if (unitsByCode.TryGetValue(code, out var existing))
                {
                    existing.OrganizationId = organizationId;
                    existing.Rename(row.Code, row.Name);
                    existing.SetKind(row.Kind);
                    existing.Active = row.Active;
                    unitObjects[code] = existing;
                    updated++;
                    results.Add(Ok(row.Line, "Unidades", code, "updated"));
                }
                else
                {
                    var unit = new OrgUnit { TenantId = tenantId, OrganizationId = organizationId };
                    unit.Rename(row.Code, row.Name);
                    unit.SetKind(row.Kind);
                    unit.Active = row.Active;
                    unitObjects[code] = unit;
                    newUnits.Add(unit);
                    created++;
                    results.Add(Ok(row.Line, "Unidades", code, "created"));
                }

                if (row.ParentCode is { Length: > 0 } parentCode
                    && !unitsByCode.ContainsKey(parentCode)
                    && !planUnitCodes.Contains(parentCode))
                {
                    throw new DomainException(ErrorCodes.NotFound, "The parent unit is not in the file or the organization.", field: "codigo_padre");
                }

                unitParents[code] = row.ParentCode;

                if (row.ManagerNumber is { Length: > 0 } managerNumber
                    && !employeesByNumber.ContainsKey(managerNumber)
                    && !planEmployeeNumbers.Contains(managerNumber))
                {
                    throw new DomainException(ErrorCodes.NotFound, "The unit lead is not in the file or the roster.", field: "encargado_num_empleado");
                }

                unitManagers[code] = row.ManagerNumber;
            }
            catch (DomainException refusal)
            {
                errors++;
                results.Add(Rejected(row.Line, "Unidades", row.Code, refusal.Code, refusal.Message));
            }
        }

        if (HasCycle(unitParents))
        {
            errors++;
            results.Add(Rejected(0, "Unidades", string.Empty, ErrorCodes.OrgCycle, "The unit parent codes form a cycle."));
        }

        foreach (var (code, parentCode) in unitParents)
        {
            if (parentCode is { Length: > 0 }
                && !unitsByCode.ContainsKey(parentCode)
                && !unitObjects.ContainsKey(parentCode))
            {
                errors++;
                results.Add(Rejected(0, "Unidades", code, ErrorCodes.NotFound, "The parent unit was rejected in this file."));
            }
        }

        var positionObjects = new Dictionary<string, Position>(StringComparer.OrdinalIgnoreCase);
        var positionParents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var newPositions = new List<Position>();
        var planPositionCodes = plan.Positions
            .Select(row => row.Code.Trim())
            .Where(code => code.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seenPositions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in plan.Positions)
        {
            try
            {
                var code = row.Code.Trim();

                if (!seenPositions.Add(code))
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The position code appears twice in the file.", field: "codigo");
                }

                if (!unitsByCode.ContainsKey(row.UnitCode) && !unitObjects.ContainsKey(row.UnitCode))
                {
                    throw new DomainException(ErrorCodes.NotFound, "The unit is not in the file or the organization.", field: "unidad_codigo");
                }

                if (row.Headcount < 1)
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The headcount is at least 1.", field: "headcount");
                }

                if (row.ParentPositionCode is { Length: > 0 } parentCode
                    && !positionsByCode.ContainsKey(parentCode)
                    && !planPositionCodes.Contains(parentCode))
                {
                    throw new DomainException(ErrorCodes.NotFound, "The parent position is not in the file or the organization.", field: "puesto_padre_codigo");
                }

                if (positionsByCode.TryGetValue(code, out var existing))
                {
                    existing.Rename(row.Code, row.Title);
                    existing.MoveToUnit(unitsByCode.TryGetValue(row.UnitCode, out var existingUnit)
                        ? existingUnit.Id
                        : unitObjects[row.UnitCode].Id);
                    existing.SetSingleHeadcount(row.Headcount == 1);
                    positionObjects[code] = existing;
                    updated++;
                    results.Add(Ok(row.Line, "Puestos", code, "updated"));
                }
                else
                {
                    var position = new Position
                    {
                        TenantId = tenantId,
                        UnitId = unitsByCode.TryGetValue(row.UnitCode, out var existingUnit)
                            ? existingUnit.Id
                            : unitObjects[row.UnitCode].Id,
                    };
                    position.Rename(row.Code, row.Title);
                    position.SetSingleHeadcount(row.Headcount == 1);
                    positionObjects[code] = position;
                    newPositions.Add(position);
                    created++;
                    results.Add(Ok(row.Line, "Puestos", code, "created"));
                }

                positionParents[code] = row.ParentPositionCode;
            }
            catch (DomainException refusal)
            {
                errors++;
                results.Add(Rejected(row.Line, "Puestos", row.Code, refusal.Code, refusal.Message));
            }
        }

        if (HasCycle(positionParents))
        {
            errors++;
            results.Add(Rejected(0, "Puestos", string.Empty, ErrorCodes.OrgCycle, "The position parent codes form a cycle."));
        }

        foreach (var row in plan.Positions)
        {
            if (!unitsByCode.ContainsKey(row.UnitCode) && !unitObjects.ContainsKey(row.UnitCode))
            {
                errors++;
                results.Add(Rejected(row.Line, "Puestos", row.Code, ErrorCodes.NotFound, "The unit was rejected in this file."));
            }

            if (row.ParentPositionCode is { Length: > 0 } parentCode
                && !positionsByCode.ContainsKey(parentCode)
                && !positionObjects.ContainsKey(parentCode))
            {
                errors++;
                results.Add(Rejected(row.Line, "Puestos", row.Code, ErrorCodes.NotFound, "The parent position was rejected in this file."));
            }
        }

        var employeeObjects = new Dictionary<string, Employee>(StringComparer.OrdinalIgnoreCase);
        var employeeManagers = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var newEmployees = new List<Employee>();
        var seenEmployees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in plan.Employees)
        {
            try
            {
                var number = row.EmployeeNumber.Trim();

                if (!seenEmployees.Add(number))
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The employee number appears twice in the file.", field: "num_empleado");
                }

                if (!row.Active)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "Inactive employees are not imported; record the termination in the staff screen.",
                        field: "activo");
                }

                if (!positionsByCode.ContainsKey(row.PositionCode) && !positionObjects.ContainsKey(row.PositionCode))
                {
                    throw new DomainException(ErrorCodes.NotFound, "The position is not in the file or the organization.", field: "puesto_codigo");
                }

                if (row.ManagerNumber is { Length: > 0 } managerNumber
                    && !employeesByNumber.ContainsKey(managerNumber)
                    && !planEmployeeNumbers.Contains(managerNumber))
                {
                    throw new DomainException(ErrorCodes.NotFound, "The manager is not in the file or the roster.", field: "jefe_num_empleado");
                }

                var email = row.WorkEmail;
                if (email is { Length: > 0 })
                {
                    if (!fileEmails.Add(email))
                    {
                        throw new DomainException(ErrorCodes.EmailAlreadyExists, "The email appears twice in the file.", field: "correo");
                    }

                    if (emails.Contains(email)
                        && (!employeesByNumber.TryGetValue(number, out var same)
                            || !string.Equals(same.WorkEmail, email, StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new DomainException(ErrorCodes.EmailAlreadyExists, "Another employee already uses that email.", field: "correo");
                    }
                }

                var position = positionsByCode.TryGetValue(row.PositionCode, out var existingPosition)
                    ? existingPosition
                    : positionObjects[row.PositionCode];

                if (employeesByNumber.TryGetValue(number, out var existing))
                {
                    if (existing.Status != EmployeeStatus.Active)
                    {
                        throw new DomainException(
                            ErrorCodes.ValidationFailed,
                            "The employee is terminated; the import does not resurrect a termination.",
                            field: "num_empleado");
                    }

                    existing.UpdateContact(row.FullName, row.WorkEmail);
                    existing.AssignTo(position.Id, position.UnitId);
                    employeeObjects[number] = existing;
                    updated++;
                    results.Add(Ok(row.Line, "Empleados", number, "updated"));
                }
                else
                {
                    var employee = new Employee { TenantId = tenantId };
                    employee.Register(row.EmployeeNumber, row.FullName, row.WorkEmail, row.HireDate);
                    employee.AssignTo(position.Id, position.UnitId);
                    employeeObjects[number] = employee;
                    newEmployees.Add(employee);
                    created++;
                    results.Add(Ok(row.Line, "Empleados", number, "created"));
                }

                employeeManagers[number] = row.ManagerNumber;
            }
            catch (DomainException refusal)
            {
                errors++;
                results.Add(Rejected(row.Line, "Empleados", row.EmployeeNumber, refusal.Code, refusal.Message));
            }
        }

        if (errors > 0 || preview)
        {
            await transaction.RollbackAsync(cancellationToken);

            return new OrganizationImportResult(preview, false, created, updated, errors, results);
        }

        foreach (var (number, managerNumber) in employeeManagers)
        {
            if (managerNumber is { Length: > 0 }
                && !employeesByNumber.ContainsKey(managerNumber)
                && !employeeObjects.ContainsKey(managerNumber))
            {
                errors++;
                results.Add(Rejected(0, "Empleados", number, ErrorCodes.NotFound, "The manager was rejected in this file."));
            }
        }

        foreach (var (code, managerNumber) in unitManagers)
        {
            if (managerNumber is { Length: > 0 }
                && !employeesByNumber.ContainsKey(managerNumber)
                && !employeeObjects.ContainsKey(managerNumber))
            {
                errors++;
                results.Add(Rejected(0, "Unidades", code, ErrorCodes.NotFound, "The unit lead was rejected in this file."));
            }
        }

        if (errors > 0)
        {
            await transaction.RollbackAsync(cancellationToken);

            return new OrganizationImportResult(false, false, created, updated, errors, results);
        }

        foreach (var unit in unitObjects.Values)
        {
            if (unitParents.TryGetValue(unit.Code, out var parentCode) && parentCode is { Length: > 0 })
            {
                unit.MoveTo(unitsByCode.TryGetValue(parentCode, out var existingParent)
                    ? existingParent.Id
                    : unitObjects[parentCode].Id);
            }
        }

        foreach (var position in positionObjects.Values)
        {
            if (positionParents.TryGetValue(position.Code, out var parentCode) && parentCode is { Length: > 0 })
            {
                position.MoveTo(positionsByCode.TryGetValue(parentCode, out var existingParent)
                    ? existingParent.Id
                    : positionObjects[parentCode].Id);
            }
        }

        db.OrgUnits.AddRange(newUnits);
        db.Positions.AddRange(newPositions);
        db.Employees.AddRange(newEmployees);
        await db.SaveChangesAsync(cancellationToken);

        foreach (var (number, managerNumber) in employeeManagers)
        {
            if (managerNumber is not { Length: > 0 })
            {
                continue;
            }

            var employee = employeeObjects[number];
            employee.AssignManager(employeesByNumber.TryGetValue(managerNumber, out var existingManager)
                ? existingManager.Id
                : employeeObjects[managerNumber].Id);
        }

        foreach (var (code, managerNumber) in unitManagers)
        {
            if (managerNumber is not { Length: > 0 })
            {
                continue;
            }

            var unit = unitObjects[code];
            unit.DesignateManager(employeesByNumber.TryGetValue(managerNumber, out var existingManager)
                ? existingManager.Id
                : employeeObjects[managerNumber].Id);
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "organization_import",
            entityId: organizationId,
            action: "import",
            before: null,
            after: new { units = plan.Units.Count, positions = plan.Positions.Count, employees = plan.Employees.Count },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new OrganizationImportResult(false, true, created, updated, 0, results);
    }

    private static bool HasCycle(IReadOnlyDictionary<string, string?> parents)
    {
        foreach (var start in parents.Keys)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var current = start;

            while (current is not null && parents.TryGetValue(current, out var parent) && parent is { Length: > 0 })
            {
                if (!seen.Add(current))
                {
                    return true;
                }

                current = parent;
            }
        }

        return false;
    }

    private static OrganizationImportRowResult Ok(int line, string sheet, string key, string status) =>
        new(line, sheet, key, status, null, null);

    private static OrganizationImportRowResult Rejected(
        int line, string sheet, string key, string code, string message) =>
        new(line, sheet, key, "rejected", code, message);
}
