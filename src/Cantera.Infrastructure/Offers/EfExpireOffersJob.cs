using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Offers;
using Cantera.Domain.Offers;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Offers;

/// <summary>
/// T-108 and OFF-06. One transaction changes the status and queues the notice. The query only sees
/// extended offers, so a second pass has nothing to close and nothing to notify.
/// </summary>
public sealed class EfExpireOffersJob(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    INotifier notifier,
    IClock clock) : IExpireOffersJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        var offers = await db.Offers
            .Where(offer => offer.Status == OfferStatus.Extended
                && offer.ExpiresOn != null
                && offer.ExpiresOn < today)
            .ToListAsync(cancellationToken);

        foreach (var offer in offers)
        {
            offer.Status = OfferStatus.Expired;

            var application = await db.Applications.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == offer.ApplicationId, cancellationToken);

            if (application is null)
            {
                continue;
            }

            var candidate = await db.Candidates.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

            if (candidate is null)
            {
                continue;
            }

            await notifier.QueueAsync(
                [new RequestNotification(NotificationKeys.OfferExpired, candidate.Email, offer.Id)],
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return offers.Count;
    }
}
