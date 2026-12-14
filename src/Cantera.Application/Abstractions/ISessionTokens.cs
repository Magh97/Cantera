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

/// <summary>IAM-09. A short-lived ticket for enrollment or for the second step of sign-in.</summary>
public sealed record IssuedTicket(string Token, int ExpiresInSeconds, Guid Id);

/// <summary>The account and ticket a valid MFA ticket names, never a session.</summary>
public sealed record MfaTicketClaims(Guid UserId, Guid TenantId, Guid TicketId);

/// <summary>V2-013. The portal session: a twelve-hour bearer that names a candidate, never an account.</summary>
public sealed record IssuedPortalSession(string AccessToken, int ExpiresInSeconds);

/// <summary>V2-013. The candidate a valid portal token names, with the tenant the host must match.</summary>
public sealed record PortalTicketClaims(Guid CandidateId, Guid TenantId, Guid AccessId);

public interface ISessionTokens
{
    /// <summary>Issues a pair. A null family starts a new session; rotation passes the family it continues.</summary>
    IssuedSession Issue(UserAccount user, Guid? familyId = null);

    /// <summary>The hash that identifies a refresh token; the raw value exists only in the response.</summary>
    string Hash(string refreshToken);

    /// <summary>A ticket that lets a user without a factor enroll one, ten minutes.</summary>
    IssuedTicket IssueMfaEnrollment(UserAccount user);

    /// <summary>A ticket that stands for a correct password until the code is verified.</summary>
    IssuedTicket IssueMfaChallenge(UserAccount user);

    /// <summary>Validates a ticket for its purpose; null when it is expired, altered or another scope.</summary>
    Task<MfaTicketClaims?> ValidateMfaTicketAsync(string? token, string scope);

    /// <summary>V2-013. Issues a twelve-hour portal bearer for one candidate. No account, no roles.</summary>
    IssuedPortalSession IssuePortal(Guid candidateId, Guid tenantId, Guid? accessId = null);

    /// <summary>V2-013. Validates a portal bearer; null when it is expired, altered or an internal token.</summary>
    Task<PortalTicketClaims?> ValidatePortalAsync(string? token);
}
