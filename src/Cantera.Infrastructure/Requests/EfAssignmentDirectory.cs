using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// V2-007. One transaction per assignment: the previous active row is closed, the new one is
/// written, the recruiter is told through the outbox and the audit entry joins the same commit.
/// </summary>
public sealed class EfAssignmentDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IProcessEventWriter events,
    INotifier notifier) : IAssignmentDirectory
{
    public async Task<AssignmentView> AssignAsync(
        Guid requestId,
        Guid recruiterUserId,
        Guid assignedBy,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var recruiter = await db.UserAccounts
            .AsNoTracking()
            .SingleAsync(user => user.Id == recruiterUserId, cancellationToken);

        var organizationId = await (
                from request in db.HeadcountRequests.AsNoTracking()
                join unit in db.OrgUnits.AsNoTracking() on request.UnitId equals unit.Id
                where request.Id == requestId
                select unit.OrganizationId)
            .SingleOrDefaultAsync(cancellationToken);

        var previous = await db.RequestAssignments
            .SingleOrDefaultAsync(assignment => assignment.RequestId == requestId && assignment.Active, cancellationToken);

        var before = previous is null
            ? null
            : new { recruiterUserId = previous.RecruiterUserId, assignedAt = previous.AssignedAt };

        if (previous is not null)
        {
            previous.Active = false;
            previous.EndedAt = now;
            previous.Reason = reason;
        }

        var assignment = new RequestAssignment
        {
            TenantId = tenantId,
            RequestId = requestId,
            RecruiterUserId = recruiterUserId,
            AssignedBy = assignedBy,
            AssignedAt = now,
            Reason = reason,
        };

        db.RequestAssignments.Add(assignment);

        await notifier.QueueAsync(
            [new RequestNotification(NotificationKeys.RequestAssigned, recruiter.Email, requestId)],
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "request_assignment",
            entityId: requestId,
            action: previous is null ? "assign" : "reassign",
            before,
            after: new { recruiterUserId, assignedAt = now },
            reason,
            cancellationToken);

        await events.WriteAsync(
            entity: "request",
            entityId: requestId,
            action: previous is null ? "assigned" : "reassigned",
            organizationId,
            data: new
            {
                recruiterUserId,
                recruiterEmail = recruiter.Email,
                priorRecruiterUserId = before is null ? (Guid?)null : before.recruiterUserId,
                reason,
                assignedAt = now,
            },
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new AssignmentView(
            assignment.Id,
            requestId,
            recruiterUserId,
            recruiter.Email,
            recruiter.FullName,
            assignedBy,
            now,
            reason);
    }

    public async Task<AssignmentView?> FindActiveAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var assignment = await (
                from row in db.RequestAssignments.AsNoTracking()
                join user in db.UserAccounts.AsNoTracking() on row.RecruiterUserId equals user.Id
                where row.RequestId == requestId && row.Active
                select new AssignmentView(
                    row.Id,
                    row.RequestId,
                    row.RecruiterUserId,
                    user.Email,
                    user.FullName,
                    row.AssignedBy,
                    row.AssignedAt,
                    row.Reason))
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return assignment;
    }

    public async Task<IReadOnlyList<UnassignedRequestView>> QueueAsync(
        Guid? organizationId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var query =
            from request in db.HeadcountRequests.AsNoTracking()
            join unit in db.OrgUnits.AsNoTracking() on request.UnitId equals unit.Id
            join position in db.Positions.AsNoTracking() on request.PositionId equals position.Id
            where request.Status == RequestStatus.Approved
                && !db.RequestAssignments.Any(assignment => assignment.RequestId == request.Id && assignment.Active)
            select new
            {
                request.Id,
                request.UnitId,
                unit.OrganizationId,
                unit.Name,
                position.Title,
                request.TargetStartDate,
                request.CreatedAt,
            };

        if (organizationId is { } organization)
        {
            query = query.Where(row => row.OrganizationId == organization);
        }

        var rows = await query
            .OrderBy(row => row.TargetStartDate == null)
            .ThenBy(row => row.TargetStartDate)
            .ThenBy(row => row.CreatedAt)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows
            .Select(row => new UnassignedRequestView(
                row.Id,
                row.UnitId,
                row.OrganizationId,
                row.Name,
                row.Title,
                row.TargetStartDate,
                row.CreatedAt,
                row.TargetStartDate is { } target && target < today))
            .ToList();
    }

    public async Task<IReadOnlyList<RecruiterLoadView>> LoadAsync(
        Guid? organizationId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var query =
            from assignment in db.RequestAssignments.AsNoTracking()
            join request in db.HeadcountRequests.AsNoTracking() on assignment.RequestId equals request.Id
            join unit in db.OrgUnits.AsNoTracking() on request.UnitId equals unit.Id
            join user in db.UserAccounts.AsNoTracking() on assignment.RecruiterUserId equals user.Id
            where assignment.Active && request.Status == RequestStatus.Approved
            select new
            {
                assignment.RecruiterUserId,
                user.Email,
                user.FullName,
                request.TargetStartDate,
                assignment.AssignedAt,
                unit.OrganizationId,
            };

        if (organizationId is { } organization)
        {
            query = query.Where(row => row.OrganizationId == organization);
        }

        var rows = await query.ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return rows
            .GroupBy(row => (row.RecruiterUserId, row.Email, row.FullName))
            .Select(group => new RecruiterLoadView(
                group.Key.RecruiterUserId,
                group.Key.Email,
                group.Key.FullName,
                group.Count(),
                group.Count(row => row.TargetStartDate is { } target && target < today),
                Math.Round(group.Average(row => (now - row.AssignedAt).TotalDays), 1)))
            .OrderByDescending(row => row.Assigned)
            .ThenBy(row => row.FullName, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<RecruiterOption>> RecruitersAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var recruiters = await (
                from assignment in db.UserRoles.AsNoTracking()
                join role in db.Roles.AsNoTracking() on assignment.RoleId equals role.Id
                join user in db.UserAccounts.AsNoTracking() on assignment.UserId equals user.Id
                where role.Key == "recruiter" && user.Active
                orderby user.FullName
                select new RecruiterOption(user.Id, user.Email, user.FullName))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return recruiters;
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An assignment is read inside a tenant; none is bound.");
}
