using Cantera.Domain.Iam;

namespace Cantera.Application.Abstractions;

/// <summary>
/// The persistence side of a session: the rotated token, the family that shares its fate,
/// and the account that has to still be active for the rotation to be allowed.
/// </summary>
public interface ISessionStore
{
    Task<RefreshToken?> FindRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken);

    Task<UserAccount?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Consumes the presented token and issues its successor in one move. The consumption
    /// is a conditional update (<c>where rotated_at is null</c>), so two requests racing
    /// with the same token cannot both win: the loser gets false and the family is revoked.
    /// </summary>
    Task<bool> RotateAsync(RefreshToken used, RefreshToken issued, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revokes every token of a family. Idempotent: a second call finds nothing to change.</summary>
    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revokes every session an account has open, across all families.</summary>
    Task RevokeAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
