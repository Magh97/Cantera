using Cantera.Application.Abstractions;
using Cantera.Application.Org.Employees;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// The roster, inside the tenant the guard bound. The unique index on the number is the
/// authority; this adapter only turns its refusal into the code the contract declares, so two
/// simultaneous requests cannot both create number 42.
/// </summary>
public sealed class EfEmployeeDirectory(CanteraDbContext db, ICurrentTenant currentTenant, IAuditWriter audit) : IEmployeeDirectory
{
    public async Task<IReadOnlyList<Employee>> ListAsync(
        Guid? positionId, Guid? unitId, EmployeeStatus? status, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var query = db.Employees.AsNoTracking();

        if (positionId is { } position)
        {
            query = query.Where(employee => employee.PositionId == position);
        }

        if (unitId is { } unit)
        {
            query = query.Where(employee => employee.UnitId == unit);
        }

        if (status is { } wanted)
        {
            query = query.Where(employee => employee.Status == wanted);
        }

        var roster = await query
            .OrderBy(employee => employee.EmployeeNumber)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return roster;
    }

    public async Task<Employee?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var employee = await db.Employees.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return employee;
    }

    public async Task<Employee?> FindByNumberAsync(string employeeNumber, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var employee = await db.Employees
            .SingleOrDefaultAsync(candidate => candidate.EmployeeNumber == employeeNumber, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return employee;
    }

    public async Task<int> CountActiveInPositionAsync(Guid positionId, Guid? excludingEmployeeId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var count = await db.Employees
            .AsNoTracking()
            .CountAsync(
                employee => employee.PositionId == positionId
                    && employee.Status == EmployeeStatus.Active
                    && (excludingEmployeeId == null || employee.Id != excludingEmployeeId),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    public async Task<Employee> AddAsync(Employee employee, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.Employees.Add(employee);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } duplicate)
        {
            throw duplicate.ConstraintName switch
            {
                "employee_work_email" => new DomainException(
                    ErrorCodes.EmailAlreadyExists,
                    "That work email already belongs to somebody in this tenant.",
                    "workEmail"),
                var name when name?.Contains("employee_number", StringComparison.Ordinal) == true => new DomainException(
                    ErrorCodes.EmployeeNumberTaken,
                    "That employee number is already used in this tenant.",
                    "employeeNumber"),
                _ => new DomainException(
                    ErrorCodes.ValidationFailed,
                    "That employee cannot be stored: a value is already in use.",
                    "unknown"),
            };
        }

        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { ConstraintName: "employee_single_headcount" })
        {
            throw new DomainException(
                ErrorCodes.PositionOccupied,
                "The position already has an active holder.",
                field: "positionId");
        }

        await transaction.CommitAsync(cancellationToken);
        return employee;
    }

    public async Task UpdateAsync(Employee employee, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.Employees.Update(employee);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { ConstraintName: "employee_single_headcount" })
        {
            throw new DomainException(
                ErrorCodes.PositionOccupied,
                "The position already has an active holder.",
                field: "positionId");
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// ORG-08 and AUD-01. The row as it was is read before the update, because the audit entry is
    /// the evidence of a change and "before" invented from the entity afterwards is not evidence.
    /// Both writes commit together or not at all.
    /// </summary>
    public async Task<Employee> TerminateAsync(Employee employee, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var before = await db.Employees
            .AsNoTracking()
            .Where(candidate => candidate.Id == employee.Id)
            .Select(candidate => new
            {
                status = candidate.Status == EmployeeStatus.Active ? "active" : "terminated",
                terminationDate = candidate.TerminationDate,
                terminationType = candidate.TerminationKind == null
                    ? null
                    : candidate.TerminationKind == TerminationKind.Voluntary ? "voluntary" : "involuntary",
                reason = candidate.TerminationReason,
            })
            .SingleAsync(cancellationToken);

        db.Employees.Update(employee);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "employee",
            entityId: employee.Id,
            action: "terminate",
            before,
            after: new
            {
                status = "terminated",
                terminationDate = employee.TerminationDate,
                terminationType = employee.TerminationKind == TerminationKind.Voluntary ? "voluntary" : "involuntary",
                reason = employee.TerminationReason,
            },
            reason: employee.TerminationReason,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return employee;
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A roster query runs inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}
