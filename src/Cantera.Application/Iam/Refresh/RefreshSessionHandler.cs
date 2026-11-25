using Cantera.Application.Abstractions;
using Cantera.Application.Errors;
using Cantera.Domain.Common;

namespace Cantera.Application.Iam.Refresh;

/// <summary>
/// IAM-07. A refresh token is single-use: presenting it rotates it. Presenting a token
/// that was already rotated is not a mistake to forgive, it is a token that leaked, so
/// the whole family dies — including the successor the legitimate client is holding.
/// That is the trade the design makes: an interrupted user re-authenticates, an attacker
/// with a copy gets nothing.
/// </summary>
public sealed class RefreshSessionHandler(ISessionStore store, ISessionTokens tokens, IClock clock)
{
    public async Task<SessionPair> HandleAsync(RefreshSessionCommand command, CancellationToken cancellationToken)
    {
        var raw = command.RefreshToken ?? string.Empty;
        var now = clock.UtcNow;

        if (raw.Length == 0)
        {
            throw new DomainException(ErrorCodes.TokenExpired, "The refresh token is required.");
        }

        var record = await store.FindRefreshTokenAsync(tokens.Hash(raw), cancellationToken);

        if (record is null)
        {
            // Unknown and expired answer the same way: a client cannot tell a fabricated
            // token from a stale one, and neither can an attacker.
            throw new DomainException(ErrorCodes.TokenExpired, "The refresh token is not valid.");
        }

        if (record.RevokedAt is not null || record.RotatedAt is not null)
        {
            await store.RevokeFamilyAsync(record.FamilyId, now, cancellationToken);
            throw new DomainException(ErrorCodes.TokenReused, "The refresh token was already used. The session is revoked.");
        }

        if (record.ExpiresAt <= now)
        {
            throw new DomainException(ErrorCodes.TokenExpired, "The refresh token expired.");
        }

        var user = await store.FindUserAsync(record.UserId, cancellationToken);

        if (user is null || !user.Active)
        {
            await store.RevokeFamilyAsync(record.FamilyId, now, cancellationToken);
            throw new DomainException(ErrorCodes.Unauthorized, "The account is not active.");
        }

        var issued = tokens.Issue(user, record.FamilyId);

        if (!await store.RotateAsync(record, issued.RefreshTokenRecord, now, cancellationToken))
        {
            // Another request consumed the same token between the read and the write.
            throw new DomainException(ErrorCodes.TokenReused, "The refresh token was already used. The session is revoked.");
        }

        return new SessionPair(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds);
    }
}
