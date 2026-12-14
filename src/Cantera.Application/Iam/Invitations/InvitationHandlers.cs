using Cantera.Application.Abstractions;
using Cantera.Application.Iam;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using System.Security.Cryptography;
using System.Text;

namespace Cantera.Application.Iam.Invitations;

/// <summary>V2-005. The one-time invitation row, read by its hash.</summary>
public interface IInvitationStore
{
    Task<UserInvitation?> FindAsync(string tokenHash, CancellationToken cancellationToken);

    Task MarkAcceptedAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>
/// V2-005. The invitation link is the credential until the password is chosen. The token is hashed
/// in the database, expires, and stops working once accepted; the password rules are the same as
/// the administrator's create-user form.
/// </summary>
public sealed class AcceptInvitationHandler(
    IInvitationStore invitations,
    IIdentityGateway identity,
    IPasswordHasher passwords,
    ISessionTokens sessions,
    IClock clock)
{
    public async Task<SessionPair> HandleAsync(
        string? token,
        string? password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DomainException(ErrorCodes.InvitationInvalid, "The invitation token is missing.");
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < UserAccount.MinimumPasswordLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The password needs at least {UserAccount.MinimumPasswordLength} characters.",
                field: "password");
        }

        if (password.Length > UserAccount.MaximumPasswordLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The password cannot exceed {UserAccount.MaximumPasswordLength} characters.",
                field: "password");
        }

        var now = clock.UtcNow;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()))).ToLowerInvariant();
        var invitation = await invitations.FindAsync(hash, cancellationToken);

        if (invitation is null || invitation.AcceptedAt is not null || invitation.ExpiresAt <= now)
        {
            throw new DomainException(ErrorCodes.InvitationInvalid, "The invitation is not valid or has expired.");
        }

        var user = await identity.FindByEmailAsync(invitation.Email, cancellationToken)
            ?? throw new DomainException(ErrorCodes.InvitationInvalid, "The invited account does not exist.");

        if (!user.Active)
        {
            throw new DomainException(ErrorCodes.InvitationInvalid, "The invited account is not active.");
        }

        user.SetPassword(await passwords.HashAsync(password, cancellationToken), mustChange: false);
        var issued = sessions.Issue(user);
        await identity.SaveAsync(user, issued.RefreshTokenRecord, cancellationToken);
        await invitations.MarkAcceptedAsync(invitation.Id, now, cancellationToken);

        return new SessionPair(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds);
    }
}
