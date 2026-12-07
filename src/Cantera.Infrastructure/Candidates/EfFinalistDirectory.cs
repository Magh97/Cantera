using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-060. The finalist of an application, one per application. The write joins the trail and the
/// audit in the same transaction, so a state and its evidence cannot disagree.
/// </summary>
public sealed class EfFinalistDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IFinalistChecklistDirectory checklist,
    IClock clock) : IFinalistDirectory
{
    public async Task<FinalistView?> GetAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.Finalists.AsNoTracking()
            .SingleOrDefaultAsync(finalist => finalist.ApplicationId == applicationId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return row is null ? null : ToView(row);
    }

    public async Task<FinalistView> ProposeAsync(
        Guid applicationId, Guid actorId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is null || candidate.AnonymizedAt is not null)
        {
            throw new DomainException(ErrorCodes.Conflict, "An erased candidate cannot be a finalist.");
        }

        var finalist = new Finalist
        {
            TenantId = TenantId(),
            ApplicationId = applicationId,
            Status = FinalistStatus.Proposed,
            ProposedBy = actorId,
            ProposedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Finalists.Add(finalist);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict, "The application already has a finalist.", field: "applicationId");
        }

        await audit.WriteAsync(
            entity: "finalist",
            entityId: finalist.Id,
            action: "propose",
            before: null,
            after: new { applicationId, status = "proposed" },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(finalist);
    }

    public Task<FinalistView> ConfirmAsync(Guid id, Guid actorId, CancellationToken cancellationToken) =>
        TransitionAsync(id, finalist => finalist.Confirm(actorId, clock.UtcNow), "confirm", cancellationToken);

    public async Task<FinalistView> ValidateAsync(Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        Guid applicationId;

        await using (var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken))
        {
            applicationId = await db.Finalists.AsNoTracking()
                .Where(finalist => finalist.Id == id)
                .Select(finalist => (Guid?)finalist.ApplicationId)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException(ErrorCodes.NotFound, "The finalist does not exist.");

            await transaction.CommitAsync(cancellationToken);
        }

        var check = await checklist.GetAsync(applicationId, cancellationToken);

        if (!check.Ready)
        {
            var blocked = check.Items.Where(item => !item.Ready).Select(item => item.Name);
            throw new DomainException(
                ErrorCodes.RequestIncomplete,
                $"The finalist checklist is blocked: {string.Join("; ", blocked)}.",
                field: "checklist");
        }

        return await TransitionAsync(id, finalist => finalist.Validate(actorId, clock.UtcNow), "validate", cancellationToken);
    }

    public Task<FinalistView> RejectAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken) =>
        TransitionAsync(
            id,
            finalist => finalist.Reject(actorId, reason, clock.UtcNow),
            "reject",
            cancellationToken,
            reason);

    private async Task<FinalistView> TransitionAsync(
        Guid id,
        Action<Finalist> change,
        string action,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var finalist = await db.Finalists
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The finalist does not exist.");

        var before = Finalist.WordOf(finalist.Status);
        change(finalist);

        await audit.WriteAsync(
            entity: "finalist",
            entityId: finalist.Id,
            action: action,
            before: new { status = before },
            after: new { status = Finalist.WordOf(finalist.Status) },
            reason: string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(finalist);
    }

    private static FinalistView ToView(Finalist finalist) => new(
        finalist.Id,
        finalist.ApplicationId,
        Finalist.WordOf(finalist.Status),
        finalist.ProposedBy,
        finalist.ProposedAt,
        finalist.ConfirmedBy,
        finalist.ConfirmedAt,
        finalist.ValidatedBy,
        finalist.ValidatedAt,
        finalist.RejectedBy,
        finalist.RejectedAt,
        finalist.RejectionReason);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A finalist is edited inside a tenant; none is bound.");
}
