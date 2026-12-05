using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Invitations;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Identity;

/// <summary>V2-005. Invitation rows, always inside the tenant the host bound.</summary>
public sealed class EfInvitationStore(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IInvitationStore
{
    public async Task<UserInvitation?> FindAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var invitation = await db.UserInvitations
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == tokenHash, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return invitation;
    }

    public async Task MarkAcceptedAsync(
        Guid invitationId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        await db.UserInvitations
            .Where(invitation => invitation.Id == invitationId && invitation.AcceptedAt == null)
            .ExecuteUpdateAsync(
                update => update.SetProperty(invitation => invitation.AcceptedAt, now),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An invitation is read inside a tenant; none is bound.");
}
