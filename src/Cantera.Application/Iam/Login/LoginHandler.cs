using Cantera.Application.Abstractions;
using Cantera.Application.Errors;
using Cantera.Application.Licensing;
using Cantera.Domain.Common;

namespace Cantera.Application.Iam.Login;

/// <summary>
/// IAM-01, IAM-02 and TEN-05. The order of the checks is the security design, not a detail:
/// an invalid licence refuses before credentials are read, unknown account and wrong password
/// answer with the same code and the same elapsed time, and a locked account answers before the
/// password is even read.
/// </summary>
public sealed class LoginHandler(
    IIdentityGateway identity,
    IPasswordHasher passwords,
    ISessionTokens sessions,
    ILicenseStatusReader license,
    IClock clock)
{
    public async Task<SessionPair> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var permission = license.Read();

        if (permission.BlocksSignIn)
        {
            // The person at the login screen gets the code and one sentence; the expiry date and
            // the reason stay on GET /license, where an administrator reads them after signing in.
            throw new DomainException(
                ErrorCodes.LicenseInvalid,
                "The installation license is invalid or has expired.");
        }

        var email = Normalize(command.Email);
        var password = command.Password ?? string.Empty;

        if (email.Length == 0 || password.Length == 0)
        {
            throw new DomainException(ErrorCodes.InvalidCredentials, "Email and password are required.");
        }

        var now = clock.UtcNow;
        var user = await identity.FindByEmailAsync(email, cancellationToken);

        if (user is null)
        {
            // The hash is verified against nothing on purpose: the time spent here is
            // what stops an unknown email from being distinguishable from a wrong password.
            await passwords.VerifyAsync(null, password, cancellationToken);
            throw new DomainException(ErrorCodes.InvalidCredentials, "The credentials are not valid.");
        }

        if (user.IsLocked(now))
        {
            // The UI specifies that the lockout message states the exact unlock minute, so
            // the remaining time leaves as Retry-After instead of being guessed by the client.
            var remaining = (int)Math.Ceiling((user.LockRemaining(now) ?? TimeSpan.Zero).TotalSeconds);
            throw new DomainException(
                ErrorCodes.AccountLocked,
                "The account is locked. Try again later.",
                retryAfterSeconds: remaining);
        }

        if (!user.Active)
        {
            await passwords.VerifyAsync(user.PasswordHash, password, cancellationToken);
            throw new DomainException(ErrorCodes.InvalidCredentials, "The credentials are not valid.");
        }

        if (!await passwords.VerifyAsync(user.PasswordHash, password, cancellationToken))
        {
            user.RegisterFailedAttempt(now);
            await identity.SaveAsync(user, null, cancellationToken);
            throw new DomainException(ErrorCodes.InvalidCredentials, "The credentials are not valid.");
        }

        user.RegisterSuccessfulSignIn();
        var issued = sessions.Issue(user);
        await identity.SaveAsync(user, issued.RefreshTokenRecord, cancellationToken);

        return new SessionPair(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds);
    }

    /// <summary>The email is compared on the lowercase form, because two accounts differing only in case are one account.</summary>
    private static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();
}
