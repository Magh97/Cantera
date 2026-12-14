using Cantera.Application.Abstractions;
using Cantera.Domain.Common;

namespace Cantera.Application.Candidates;

/// <summary>V2-014. The pair the portal hands back: the bearer and its window.</summary>
public sealed record PortalAuthResult(string AccessToken, int ExpiresIn);

/// <summary>
/// V2-014. The portal sign-in: the access id and the CURP are verified by the identity directory,
/// which counts failures and locks; a verified candidate receives the twelve-hour portal bearer.
/// An empty value is refused with the same answer as a wrong one, so the endpoint does not teach
/// which half is missing.
/// </summary>
public sealed class PortalAuthHandler(
    ICandidatePortalIdentityDirectory identities,
    ISessionTokens sessions)
{
    public async Task<PortalAuthResult> HandleAsync(
        Guid tenantId, Guid accessId, string? curp, CancellationToken cancellationToken)
    {
        if (accessId == Guid.Empty || string.IsNullOrWhiteSpace(curp))
        {
            throw new DomainException(ErrorCodes.Unauthorized, "The portal access is not valid.");
        }

        var candidateId = await identities.VerifyAsync(accessId, curp, cancellationToken);
        var session = sessions.IssuePortal(candidateId, tenantId, accessId);

        return new PortalAuthResult(session.AccessToken, session.ExpiresInSeconds);
    }
}
