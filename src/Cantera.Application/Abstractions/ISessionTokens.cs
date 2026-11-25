using Cantera.Domain.Iam;

namespace Cantera.Application.Abstractions;

/// <summary>
/// What a successful sign-in hands back. The raw refresh token is returned once and
/// never stored: the database keeps its hash, so a dump of the table cannot be replayed.
/// </summary>
public sealed record IssuedSession(
    string AccessToken,
    int ExpiresInSeconds,
    string RefreshToken,
    RefreshToken RefreshTokenRecord);

public interface ISessionTokens
{
    /// <summary>Issues a pair. A null family starts a new session; rotation passes the family it continues.</summary>
    IssuedSession Issue(UserAccount user, Guid? familyId = null);

    /// <summary>The hash that identifies a refresh token; the raw value exists only in the response.</summary>
    string Hash(string refreshToken);
}
