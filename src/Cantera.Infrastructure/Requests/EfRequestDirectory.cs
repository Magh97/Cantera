using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// The requests, inside the tenant the guard bound. The trigger is the authority on a replacement
/// naming somebody who left; this adapter turns its refusal into the code the contract declares,
/// so a race between reading the roster and writing the request still ends in a sentence the
/// screen can show.
///
/// Every write opens one transaction, writes the change and its audit entry, and commits both:
/// the evidence AUD-01 asks for is not a second request that could fail on its own.
/// </summary>
public sealed class EfRequestDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    INotifier notifier,
    IClock clock,
    IProcessEventWriter? processEvents = null) : IRequestDirectory
{
    public async Task<RequestView> AddAsync(HeadcountRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.HeadcountRequests.Add(request);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { ConstraintName: "headcount_request_replacement_terminated" })
        {
            throw new DomainException(
                ErrorCodes.ReplacementEmployeeRequired,
                "A replacement names an employee of this tenant who has left.",
                field: "replacesEmployeeId");
        }

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }

    public async Task<HeadcountRequest?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var request = await db.HeadcountRequests.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    /// <summary>The trail in the order it happened, with the actor's name from the account row.</summary>
    public async Task<IReadOnlyList<ApprovalView>> ApprovalsAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var approvals = await db.RequestApprovals.AsNoTracking()
            .Where(approval => approval.RequestId == requestId)
            .OrderBy(approval => approval.Round)
            .ThenBy(approval => approval.Level)
            .ToListAsync(cancellationToken);

        var actorIds = approvals
            .Where(approval => approval.ActorId is not null)
            .Select(approval => approval.ActorId!.Value)
            .Distinct()
            .ToList();

        var names = await db.UserAccounts.AsNoTracking()
            .Where(account => actorIds.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, account => account.FullName, cancellationToken);

        var rows = Views(approvals, names);

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    /// <summary>
    /// NFR-1.1. The list needs the trail of every pending request; asking one by one turned a
    /// backlog of 63 into ~190 round trips per page. One query for the rows and one for the
    /// actor names, grouped by request.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ApprovalView>>> ApprovalsForAsync(
        IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken)
    {
        if (requestIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ApprovalView>>();
        }

        await using var transaction = await BeginAsync(cancellationToken);

        var approvals = await db.RequestApprovals.AsNoTracking()
            .Where(approval => requestIds.Contains(approval.RequestId))
            .OrderBy(approval => approval.RequestId)
            .ThenBy(approval => approval.Round)
            .ThenBy(approval => approval.Level)
            .ToListAsync(cancellationToken);

        var actorIds = approvals
            .Where(approval => approval.ActorId is not null)
            .Select(approval => approval.ActorId!.Value)
            .Distinct()
            .ToList();

        var names = await db.UserAccounts.AsNoTracking()
            .Where(account => actorIds.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, account => account.FullName, cancellationToken);

        var rows = approvals
            .GroupBy(approval => approval.RequestId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ApprovalView>)Views(group, names));

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<RequestView> SubmitAsync(
        HeadcountRequest request,
        RequestApproval? automatic,
        IReadOnlyList<RequestNotification> notifications,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.HeadcountRequests.Update(request);

        if (automatic is not null)
        {
            db.RequestApprovals.Add(automatic);
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "headcount_request",
            entityId: request.Id,
            action: "submit",
            before: new { status = "draft" },
            after: new { status = HeadcountRequest.WordOf(request.Status), automatic = automatic?.Level },
            reason: null,
            cancellationToken);

        await notifier.QueueAsync(notifications, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }

    public async Task<RequestView> ScheduleAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.HeadcountRequests.Update(request);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "headcount_request",
            entityId: request.Id,
            action: "schedule",
            before: null,
            after: new { scheduledAt = request.ScheduledAt },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }

    public async Task<RequestView> CancelScheduleAsync(
        HeadcountRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.HeadcountRequests.Update(request);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "headcount_request",
            entityId: request.Id,
            action: "cancel_schedule",
            before: new { scheduledAt = request.ScheduledAt },
            after: null,
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }
    public async Task<IReadOnlyList<HeadcountRequest>> DueScheduledAsync(
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var rows = await db.HeadcountRequests
            .Where(request => request.Status == RequestStatus.Draft
                && request.ScheduledAt != null
                && request.SentAt == null
                && request.ScheduledAt <= now)
            .OrderBy(request => request.ScheduledAt)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    /// <summary>Newest first, optionally filtered by state: the inbox reads pending, the list reads all.</summary>
    public Task<IReadOnlyList<HeadcountRequest>> ListAsync(
        RequestStatus? status, CancellationToken cancellationToken) =>
        ListVisibleAsync(status, organizations: null, cancellationToken);

    public async Task<IReadOnlyList<HeadcountRequest>> ListVisibleAsync(
        RequestStatus? status,
        IReadOnlySet<Guid>? organizations,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var query =
            from request in db.HeadcountRequests.AsNoTracking()
            join unit in db.OrgUnits.AsNoTracking() on request.UnitId equals unit.Id
            select new { Request = request, unit.OrganizationId };

        if (status is { } wanted)
        {
            query = query.Where(row => row.Request.Status == wanted);
        }

        if (organizations is not null)
        {
            query = query.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var rows = await query
            .OrderByDescending(row => row.Request.CreatedAt)
            .Take(200)
            .Select(row => row.Request)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<RequestView> CancelAsync(
        HeadcountRequest request, string reason, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.HeadcountRequests.Update(request);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "headcount_request",
            entityId: request.Id,
            action: "cancel",
            before: new { status = "pending_approval or approved" },
            after: new { status = HeadcountRequest.WordOf(request.Status) },
            reason,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }

    public async Task<RequestView> DecideAsync(
        HeadcountRequest request,
        RequestApproval approval,
        IReadOnlyList<RequestNotification> notifications,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.RequestApprovals.Add(approval);
        db.HeadcountRequests.Update(request);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                "This level already decided this round.",
                field: "level");
        }

        await audit.WriteAsync(
            entity: "headcount_request",
            entityId: request.Id,
            action: approval.Decision == ApprovalDecision.Approved ? "approve" : "reject",
            before: new { status = "pending_approval", round = request.ApprovalRound },
            after: new
            {
                status = HeadcountRequest.WordOf(request.Status),
                round = request.ApprovalRound,
                level = approval.Level,
                decision = approval.Decision == ApprovalDecision.Approved ? "approved" : "rejected",
            },
            reason: approval.Reason,
            cancellationToken);

        await notifier.QueueAsync(notifications, cancellationToken);

        await TerminateEmployeeAsync(request, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }

    /// <summary>
    /// V2-052. The final approval of a termination ends the employee with its date and kind when
    /// the date has arrived. An employee already terminated is left alone, and a future date waits
    /// for 2.0.6 to close the contract on its day.
    /// </summary>
    private async Task TerminateEmployeeAsync(HeadcountRequest request, CancellationToken cancellationToken)
    {
        if (request.Status != RequestStatus.Approved
            || request.Kind != RequestKind.Termination
            || request.TerminatesEmployeeId is not { } employeeId
            || request.TerminationDate is not { } date)
        {
            return;
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        var employee = await db.Employees.SingleOrDefaultAsync(candidate => candidate.Id == employeeId, cancellationToken);

        if (employee is null || employee.Status != Domain.Org.EmployeeStatus.Active)
        {
            return;
        }

        var kind = request.TerminationKind ?? Domain.Org.TerminationKind.Voluntary;
        var reason = $"Baja aprobada por la solicitud {request.Id}.";

        // V2-077. A departure dated ahead is scheduled on the employee, not written as a fact yet;
        // the worker closes it on its day. A departure already due is written now.
        if (date > today)
        {
            employee.ScheduleTermination(kind, date, reason, today);

            await audit.WriteAsync(
                entity: "employee",
                entityId: employee.Id,
                action: "schedule_termination",
                before: new { status = "active" },
                after: new
                {
                    status = "active",
                    scheduledDate = date,
                    kind = kind == Domain.Org.TerminationKind.Voluntary ? "voluntary" : "involuntary",
                },
                reason: reason,
                cancellationToken);

            if (processEvents is not null)
            {
                await processEvents.WriteAsync(
                    entity: "request",
                    entityId: request.Id,
                    action: "termination.scheduled",
                    organizationId: null,
                    data: new
                    {
                        employeeId = employee.Id,
                        date,
                        kind = kind == Domain.Org.TerminationKind.Voluntary ? "voluntary" : "involuntary",
                    },
                    cancellationToken);
            }

            return;
        }

        employee.Terminate(kind, date, reason, today);

        await audit.WriteAsync(
            entity: "employee",
            entityId: employee.Id,
            action: "terminate",
            before: new { status = "active" },
            after: new
            {
                status = "terminated",
                date,
                kind = kind == Domain.Org.TerminationKind.Voluntary ? "voluntary" : "involuntary",
            },
            reason: reason,
            cancellationToken);

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "request",
                entityId: request.Id,
                action: "termination.applied",
                organizationId: null,
                data: new
                {
                    employeeId = employee.Id,
                    date,
                    kind = kind == Domain.Org.TerminationKind.Voluntary ? "voluntary" : "involuntary",
                },
                cancellationToken);
        }
    }

    private static List<ApprovalView> Views(
        IEnumerable<RequestApproval> approvals,
        IReadOnlyDictionary<Guid, string> names) =>
        approvals
            .Select(approval => new ApprovalView(
                approval.Round,
                approval.Level,
                approval.Decision == ApprovalDecision.Approved ? "approved" : "rejected",
                approval.Reason,
                approval.ActorId,
                approval.ActorId is { } actor ? names.GetValueOrDefault(actor) : null,
                approval.RoleAtDecision,
                approval.DecidedAt))
            .ToList();

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A request is written inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}
