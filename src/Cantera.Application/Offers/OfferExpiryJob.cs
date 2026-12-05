namespace Cantera.Application.Offers;

/// <summary>
/// OFF-06. The scheduled job that closes an extended offer whose expiry has passed. It runs once per
/// worker pass; the status change and the notice are one transaction, and the second pass finds no
/// extended offer with that date, so the notice is written once.
/// </summary>
public interface IExpireOffersJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
