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

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An assignment is read inside a tenant; none is bound.");
}
