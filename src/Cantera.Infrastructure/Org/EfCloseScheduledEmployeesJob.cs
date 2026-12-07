using Cantera.Application.Abstractions;
using Cantera.Application.Org.Employees;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// V2-076 and V2-077. Every active employee whose scheduled day has arrived is terminated with that
/// day and its kind; a future day is left alone. The audit entry and the row share the transaction.
/// </summary>
public sealed class EfCloseScheduledEmployeesJob(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : ICloseScheduledEmployeesJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("The close pass runs inside a tenant; none is bound.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var due = await db.Employees
            .Where(employee => employee.Status == EmployeeStatus.Active
                && employee.ScheduledTerminationDate != null
                && employee.ScheduledTerminationDate <= today)
            .OrderBy(employee => employee.ScheduledTerminationDate)
            .ToListAsync(cancellationToken);

        foreach (var employee in due)
        {
            var date = employee.ScheduledTerminationDate!.Value;
            var kind = employee.ScheduledTerminationKind ?? TerminationKind.Involuntary;
            var reason = employee.ScheduledTerminationReason ?? "Baja programada.";

            employee.Terminate(kind, date, reason, today);
            employee.ScheduledTerminationDate = null;
            employee.ScheduledTerminationKind = null;
            employee.ScheduledTerminationReason = null;

            await audit.WriteAsync(
                entity: "employee",
                entityId: employee.Id,
                action: "terminate",
                before: new { status = "active" },
                after: new { status = "terminated", date, kind = kind == TerminationKind.Voluntary ? "voluntary" : "involuntary" },
                reason: reason,
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return due.Count;
    }
}
