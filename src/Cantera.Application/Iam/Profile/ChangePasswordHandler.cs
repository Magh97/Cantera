using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Application.Iam.Profile;

public sealed record ChangePasswordCommand(string? CurrentPassword, string? NewPassword);

/// <summary>
/// S-08. The signed-in account replaces its own password. The current password is verified before
/// anything changes, the new one respects the same length rules as every other password, and every
/// open session dies: the caller gets a fresh session family, so another device holding an old
/// access token loses it on its very next request (S-06 reads the family from the database).
/// </summary>
public sealed class ChangePasswordHandler(
    IIdentityGateway identity,
    IPasswordHasher passwords,
    ISessionTokens sessions,
    ISessionStore sessionStore,
    IClock clock)
{
    public async Task<SessionPair> HandleAsync(
        Guid userId, ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByIdAsync(userId, cancellationToken);

        if (user is null || !user.Active)
        {
            throw new DomainException(ErrorCodes.Unauthorized, "The account is not active.");
        }

        var now = clock.UtcNow;

        if (user.IsLocked(now))
        {
            var remaining = (int)Math.Ceiling((user.LockRemaining(now) ?? TimeSpan.Zero).TotalSeconds);
            throw new DomainException(
                ErrorCodes.AccountLocked,
                "The account is locked. Try again later.",
                retryAfterSeconds: remaining);
        }

        var current = command.CurrentPassword ?? string.Empty;

        if (!await passwords.VerifyAsync(user.PasswordHash, current, cancellationToken))
        {
            user.RegisterFailedAttempt(now);
            await identity.SaveAsync(user, null, cancellationToken);

            throw new DomainException(
                ErrorCodes.InvalidCredentials,
                "The current password is not valid.",
                field: "currentPassword");
        }

        var next = command.NewPassword ?? string.Empty;

        if (next.Length < UserAccount.MinimumPasswordLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The password needs at least {UserAccount.MinimumPasswordLength} characters.",
                field: "newPassword");
        }

        if (next.Length > UserAccount.MaximumPasswordLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The password cannot exceed {UserAccount.MaximumPasswordLength} characters.",
                field: "newPassword");
        }

        if (string.Equals(next, current, StringComparison.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The new password must be different from the current one.",
                field: "newPassword");
        }

        user.SetPassword(await passwords.HashAsync(next, cancellationToken), mustChange: false);
        await sessionStore.RevokeAllForUserAsync(user.Id, now, cancellationToken);

        var issued = sessions.Issue(user);
        await identity.SaveAsync(user, issued.RefreshTokenRecord, cancellationToken);

        return new SessionPair(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds);
    }
}
