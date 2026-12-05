using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Oidc;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// IAM-08. The state, the PKCE verifier, the nonce and the ticket are rows: the callback consumes
/// the state with a conditional update and the exchange consumes the ticket the same way, so a
/// replayed URL wins nothing.
/// </summary>
public sealed class EfOidcLoginStore(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IOidcLoginStore
{
    public async Task CreateAsync(OidcLogin login, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        login.TenantId = tenantId;

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);
        db.OidcLogins.Add(login);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<OidcLogin?> FindStateAsync(Guid state, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var login = await db.OidcLogins
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == state, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return login;
    }

    public async Task<bool> CompleteAsync(
        Guid state,
        Guid userId,
        string ticket,
        DateTimeOffset expiresAt,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var completed = await db.OidcLogins
            .Where(candidate => candidate.Id == state
                && candidate.CallbackAt == null
                && candidate.ExpiresAt > now)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(candidate => candidate.CallbackAt, now)
                    .SetProperty(candidate => candidate.UserId, userId)
                    .SetProperty(candidate => candidate.Ticket, ticket)
                    .SetProperty(candidate => candidate.ExpiresAt, expiresAt),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return completed > 0;
    }

    public async Task<OidcLogin?> ConsumeTicketAsync(string ticket, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var consumed = await db.OidcLogins
            .Where(candidate => candidate.Ticket == ticket
                && candidate.ConsumedAt == null
                && candidate.ExpiresAt > now)
            .ExecuteUpdateAsync(
                update => update.SetProperty(candidate => candidate.ConsumedAt, now),
                cancellationToken);

        var login = consumed == 0
            ? null
            : await db.OidcLogins
                .AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Ticket == ticket, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return login;
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A directory sign-in belongs to a tenant; none is bound.");
}
