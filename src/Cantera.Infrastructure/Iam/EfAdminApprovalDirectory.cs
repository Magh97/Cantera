using Cantera.Application.Abstractions;
using Cantera.Application.Iam;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Iam;

/// <summary>
/// G3. The queue row, its target label and the two administrators around it. Every read opens a
/// tenant transaction, so the same row never crosses a tenant and the labels are resolved under
/// the same policy as the request.
/// </summary>
public sealed class EfAdminApprovalDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IAdminApprovalDirectory
{
    public async Task<AdminApprovalView?> FindPendingAsync(
        string action, Guid targetId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.AdminActionApprovals.AsNoTracking()
            .Where(approval => approval.Action == action
                && approval.TargetId == targetId
                && approval.Status == AdminApprovalStatus.Pending)
            .OrderByDescending(approval => approval.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var views = row is null ? [] : await BuildViewsAsync([row], cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return views.Count == 0 ? null : views[0];
    }

    public async Task<AdminApprovalView> AddAsync(
        string action, Guid targetId, string? reason, Guid requestedBy, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var existing = await db.AdminActionApprovals.AsNoTracking()
            .Where(approval => approval.Action == action
                && approval.TargetId == targetId
                && approval.Status == AdminApprovalStatus.Pending)
            .OrderByDescending(approval => approval.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            var existingViews = await BuildViewsAsync([existing], cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return existingViews[0];
        }

        var row = AdminActionApproval.Request(tenantId, action, targetId, reason, requestedBy, clock.UtcNow);
        db.AdminActionApprovals.Add(row);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException conflict) when (IsPendingConflict(conflict))
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(cancellationToken);

            await using var retry = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);
            var winner = await db.AdminActionApprovals.AsNoTracking()
                .SingleOrDefaultAsync(
                    approval => approval.Action == action
                        && approval.TargetId == targetId
                        && approval.Status == AdminApprovalStatus.Pending,
                    cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.Conflict,
                    "The pending approval could not be read after a concurrent request.");

            var winnerViews = await BuildViewsAsync([winner], cancellationToken);
            await retry.CommitAsync(cancellationToken);
            return winnerViews[0];
        }

        await audit.WriteAsync(
            "admin_approval",
            row.Id,
            "requested",
            null,
            new { action = row.Action, targetId = row.TargetId, reason = row.Reason },
            null,
            cancellationToken);

        var views = await BuildViewsAsync([row], cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return views[0];
    }

    public async Task<AdminApprovalView?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.AdminActionApprovals.AsNoTracking()
            .SingleOrDefaultAsync(approval => approval.Id == id, cancellationToken);

        var views = row is null ? [] : await BuildViewsAsync([row], cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return views.Count == 0 ? null : views[0];
    }

    public async Task<IReadOnlyList<AdminApprovalView>> ListAsync(
        string? status, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.AdminActionApprovals.AsNoTracking();

        if (status is not null)
        {
            query = query.Where(approval => approval.Status == status);
        }

        var rows = await query
            .OrderByDescending(approval => approval.RequestedAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        var views = await BuildViewsAsync(rows, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return views;
    }

    public async Task<AdminApprovalView> ClaimAsync(
        Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var now = clock.UtcNow;

        var updated = await db.AdminActionApprovals
            .Where(approval => approval.Id == id
                && approval.Status == AdminApprovalStatus.Pending
                && approval.RequestedBy != actorId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(approval => approval.Status, AdminApprovalStatus.Approved)
                    .SetProperty(approval => approval.DecidedBy, actorId)
                    .SetProperty(approval => approval.DecidedAt, now)
                    .SetProperty(approval => approval.DecisionReason, (string?)null),
                cancellationToken);

        if (updated == 0)
        {
            var failure = await DecisionFailureAsync(id, actorId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw failure;
        }

        var row = await db.AdminActionApprovals.AsNoTracking()
            .SingleAsync(approval => approval.Id == id, cancellationToken);

        await audit.WriteAsync(
            "admin_approval",
            row.Id,
            "approved",
            null,
            new { action = row.Action, targetId = row.TargetId, status = row.Status },
            null,
            cancellationToken);

        var views = await BuildViewsAsync([row], cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return views[0];
    }

    public async Task ReleaseAsync(Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var updated = await db.AdminActionApprovals
            .Where(approval => approval.Id == id
                && approval.Status == AdminApprovalStatus.Approved
                && approval.DecidedBy == actorId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(approval => approval.Status, AdminApprovalStatus.Pending)
                    .SetProperty(approval => approval.DecidedBy, (Guid?)null)
                    .SetProperty(approval => approval.DecidedAt, (DateTimeOffset?)null)
                    .SetProperty(approval => approval.DecisionReason, (string?)null),
                cancellationToken);

        if (updated > 0)
        {
            await audit.WriteAsync(
                "admin_approval",
                id,
                "released",
                null,
                new { status = AdminApprovalStatus.Pending, reason = "execution failed" },
                null,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<AdminApprovalView> RejectAsync(
        Guid id, Guid actorId, string reason, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var now = clock.UtcNow;
        var rejection = reason.Trim();

        var updated = await db.AdminActionApprovals
            .Where(approval => approval.Id == id
                && approval.Status == AdminApprovalStatus.Pending
                && approval.RequestedBy != actorId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(approval => approval.Status, AdminApprovalStatus.Rejected)
                    .SetProperty(approval => approval.DecidedBy, actorId)
                    .SetProperty(approval => approval.DecidedAt, now)
                    .SetProperty(approval => approval.DecisionReason, rejection),
                cancellationToken);

        if (updated == 0)
        {
            var failure = await DecisionFailureAsync(id, actorId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw failure;
        }

        var row = await db.AdminActionApprovals.AsNoTracking()
            .SingleAsync(approval => approval.Id == id, cancellationToken);

        await audit.WriteAsync(
            "admin_approval",
            row.Id,
            "rejected",
            null,
            new { action = row.Action, targetId = row.TargetId, status = row.Status, reason = row.DecisionReason },
            null,
            cancellationToken);

        var views = await BuildViewsAsync([row], cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return views[0];
    }

    private async Task<DomainException> DecisionFailureAsync(
        Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        var existing = await db.AdminActionApprovals.AsNoTracking()
            .SingleOrDefaultAsync(approval => approval.Id == id, cancellationToken);

        if (existing is null)
        {
            return new DomainException(ErrorCodes.NotFound, "The approval request does not exist.");
        }

        if (existing.RequestedBy == actorId)
        {
            return new DomainException(
                ErrorCodes.SecondAdministratorRequired,
                "A second administrator has to decide this request.",
                field: "approver");
        }

        return new DomainException(ErrorCodes.Conflict, "This approval has already been decided.");
    }

    private static bool IsPendingConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "admin_approval_pending_ix",
        };

    private async Task<List<AdminApprovalView>> BuildViewsAsync(
        List<AdminActionApproval> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var userIds = rows
            .SelectMany(row => new[] { row.RequestedBy, row.DecidedBy, row.Action == AdminActions.UserDeactivate ? row.TargetId : null })
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Email, cancellationToken);

        var candidateIds = rows
            .Where(row => row.Action == AdminActions.CandidateErase)
            .Select(row => row.TargetId)
            .Distinct()
            .ToList();

        var candidateNames = await db.Candidates.AsNoTracking()
            .Where(candidate => candidateIds.Contains(candidate.Id))
            .ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.FullName, cancellationToken);

        return rows.Select(row =>
        {
            var targetLabel = row.Action == AdminActions.CandidateErase
                ? candidateNames.GetValueOrDefault(row.TargetId, row.TargetId.ToString("D"))
                : users.GetValueOrDefault(row.TargetId, row.TargetId.ToString("D"));

            return new AdminApprovalView(
                row.Id,
                row.Action,
                row.TargetId,
                targetLabel,
                row.Reason,
                row.RequestedBy,
                users.GetValueOrDefault(row.RequestedBy),
                row.RequestedAt,
                row.Status,
                row.DecidedBy,
                row.DecidedBy is { } decidedBy ? users.GetValueOrDefault(decidedBy) : null,
                row.DecidedAt,
                row.DecisionReason);
        }).ToList();
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An approval runs inside a tenant; none is bound.");
}
