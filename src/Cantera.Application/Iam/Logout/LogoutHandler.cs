using Cantera.Application.Abstractions;

namespace Cantera.Application.Iam.Logout;

/// <summary>
/// POST /auth/logout. Revokes the family the access token belongs to: the token carries
/// a <c>sid</c> claim that names it, so signing out on one device does not have to end
/// every session the user has open.
/// </summary>
public sealed class LogoutHandler(ISessionStore store, IClock clock)
{
    public async Task HandleAsync(Guid familyId, CancellationToken cancellationToken) =>
        await store.RevokeFamilyAsync(familyId, clock.UtcNow, cancellationToken);
}
