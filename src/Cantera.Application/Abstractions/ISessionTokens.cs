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
    IssuedSession Issue(UserAccount user);
}
