using Cantera.Application.Abstractions;

namespace Cantera.Application.Iam.Login;

/// <summary>
/// IAM-09. Sign-in has three answers now: a session, a challenge for the code, or the ticket that
/// lets an administrator without a factor enroll one. Only the first is a session.
/// </summary>
public sealed record LoginResult(
    SessionPair? Session,
    string? MfaChallenge,
    string? MfaEnrollmentToken,
    int? MfaExpiresIn)
{
    public static LoginResult SignedIn(SessionPair pair) => new(pair, null, null, null);

    public static LoginResult Challenge(IssuedTicket ticket) =>
        new(null, ticket.Token, null, ticket.ExpiresInSeconds);

    public static LoginResult Enroll(IssuedTicket ticket) =>
        new(null, null, ticket.Token, ticket.ExpiresInSeconds);
}
