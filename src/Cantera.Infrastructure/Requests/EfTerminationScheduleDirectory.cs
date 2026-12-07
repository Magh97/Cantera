using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// V2-078 and V2-079. The approved departure still ahead is withdrawn or moved on the employee and
/// on its request in one transaction, with the previous date in the audit.
/// </summary>
public sealed class EfTerminationScheduleDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    INotifier notifier,
    IClock clock,
    IProcessEventWriter? processEvents = null) : ITerminationScheduleDirectory
{
    public async Task<TerminationScheduleView> CancelAsync(
        Guid requestId, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var (request, employee, today) = await LoadAsync(requestId, cancellationToken);

        if (request.TerminationDate is not { } date || date <= today)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "Only a departure dated ahead is cancelled.",
                field: "status");
        }

        employee.CancelScheduledTermination();
        request.Status = RequestStatus.Cancelled;

        await audit.WriteAsync(
            entity: "request",
            entityId: request.Id,
            action: "cancel_termination",
            before: new { status = "approved", date },
            after: new { status = "cancelled" },
            reason: reason,
            cancellationToken);

        await audit.WriteAsync(
            entity: "employee",
            entityId: employee.Id,
            action: "cancel_scheduled_termination",
            before: new { scheduledDate = date },
            after: new { scheduledDate = (DateOnly?)null },
            reason: reason,
            cancellationToken);

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "request",
                entityId: request.Id,
                action: "termination.cancelled",
                organizationId: null,
                data: new { employeeId = employee.Id, date },
                cancellationToken);
        }

        await NotifyAsync(request, NotificationKeys.TerminationCancelled, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return View(request, employee);
    }

    public async Task<TerminationScheduleView> RescheduleAsync(
        Guid requestId, DateOnly newDate, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var (request, employee, today) = await LoadAsync(requestId, cancellationToken);

        if (request.TerminationDate is not { } previous || previous <= today)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "Only a departure dated ahead is moved.",
                field: "status");
        }

        employee.RescheduleTermination(newDate, reason, today);
        request.TerminationDate = newDate;

        await audit.WriteAsync(
            entity: "request",
            entityId: request.Id,
            action: "reschedule_termination",
            before: new { date = previous },
            after: new { date = newDate },
            reason: reason,
            cancellationToken);

        await audit.WriteAsync(
            entity: "employee",
            entityId: employee.Id,
            action: "reschedule_scheduled_termination",
            before: new { scheduledDate = previous },
            after: new { scheduledDate = newDate },
            reason: reason,
            cancellationToken);

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "request",
                entityId: request.Id,
                action: "termination.rescheduled",
                organizationId: null,
                data: new { employeeId = employee.Id, previous, date = newDate },
                cancellationToken);
        }

        await NotifyAsync(request, NotificationKeys.TerminationRescheduled, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return View(request, employee);
    }

    private async Task NotifyAsync(
        HeadcountRequest request, string template, CancellationToken cancellationToken)
    {
        var email = await db.UserAccounts.AsNoTracking()
            .Where(user => user.Id == request.RequesterId)
            .Select(user => user.Email)
            .SingleOrDefaultAsync(cancellationToken);

        await notifier.QueueAsync(
            [new RequestNotification(template, email ?? string.Empty, request.Id)],
            cancellationToken);
    }

    private async Task<(HeadcountRequest Request, Employee Employee, DateOnly Today)> LoadAsync(
        Guid requestId, CancellationToken cancellationToken)
    {
        var request = await db.HeadcountRequests
            .SingleOrDefaultAsync(candidate => candidate.Id == requestId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        if (request.Kind != RequestKind.Termination
            || request.Status != RequestStatus.Approved
            || request.TerminatesEmployeeId is not { } employeeId)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                "Only an approved termination is cancelled or moved.",
                field: "status");
        }

        var employee = await db.Employees
            .SingleOrDefaultAsync(candidate => candidate.Id == employeeId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The employee does not exist.");

        if (employee.Status != EmployeeStatus.Active || employee.ScheduledTerminationDate is null)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "The employee has no scheduled departure.",
                field: "status");
        }

        return (request, employee, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A termination lives inside a tenant; none is bound.");

    private static TerminationScheduleView View(HeadcountRequest request, Employee employee) => new(
        request.Id,
        employee.Id,
        request.TerminationDate,
        request.Status == RequestStatus.Cancelled ? "cancelled" : "approved",
        employee.Status == EmployeeStatus.Active ? "active" : "terminated");
}
