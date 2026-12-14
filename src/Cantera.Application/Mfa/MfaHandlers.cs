using Cantera.Application.Abstractions;
using Cantera.Application.Iam;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;

namespace Cantera.Application.Mfa;

/// <summary>
/// IAM-09. Enrollment does not write the secret: the authenticator may still have the wrong
/// account, and a stored secret nobody proved is a factor that locks the user out. Confirm writes
/// it only after a code verifies.
/// </summary>
public sealed class EnrollMfaHandler(IIdentityGateway identity, ITotp totp)
{
    public async Task<MfaEnrollmentView> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await identity.FindByIdAsync(userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The account does not exist.");

        if (user.MfaSecretEncrypted is { Length: > 0 })
        {
            throw new DomainException(
                ErrorCodes.MfaAlreadyEnabled,
                "MFA is already enabled for this account.");
        }

        var secret = totp.CreateSecret();
        return new MfaEnrollmentView(secret, totp.OtpauthUri("Cantera", user.Email, secret));
    }
}

public sealed class ConfirmMfaHandler(
    IIdentityGateway identity,
    ITotp totp,
    ISecretProtector protector,
    IClock clock)
{
    public async Task<MfaConfirmationView> HandleAsync(
        Guid userId, string? secret, string? code, CancellationToken cancellationToken)
    {
        var trimmed = (secret ?? string.Empty).Trim();

        if (trimmed.Length == 0 || string.IsNullOrWhiteSpace(code))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The secret and a verification code are required.",
                field: trimmed.Length == 0 ? "secret" : "code");
        }

        var user = await identity.FindByIdAsync(userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The account does not exist.");

        if (user.MfaSecretEncrypted is { Length: > 0 })
        {
            throw new DomainException(
                ErrorCodes.MfaAlreadyEnabled,
                "MFA is already enabled for this account.");
        }

        var step = totp.VerifyStep(trimmed, code, clock.UtcNow);

        if (step is null || !user.TryAcceptMfaStep(step.Value))
        {
            throw new DomainException(
                ErrorCodes.MfaCodeInvalid,
                "The verification code is not valid.",
                field: "code");
        }

        user.MfaSecretEncrypted = protector.Protect(trimmed);
        await identity.SaveAsync(user, null, cancellationToken);

        return new MfaConfirmationView(true);
    }
}

/// <summary>
/// IAM-09. The challenge is a short-lived signed ticket, not a session: verifying the code is the
/// only way it becomes one. A wrong code counts against the same lockout budget as a wrong password.
/// </summary>
public sealed class VerifyMfaHandler(
    IIdentityGateway identity,
    ISessionTokens sessions,
    ITotp totp,
    ISecretProtector protector,
    IClock clock,
    ITenantResolver resolver,
    ITenantContext context)
{
    public async Task<SessionPair> HandleAsync(
        string? challenge, string? code, CancellationToken cancellationToken)
    {
        var ticket = await sessions.ValidateMfaTicketAsync(challenge, MfaScopes.Challenge)
            ?? throw new DomainException(ErrorCodes.InvalidCredentials, "The challenge is not valid.");

        // TEN-07: the challenge was issued on a host; it is only useful on that tenant's host.
        var hostTenant = await resolver.ResolveAsync(context.Host, cancellationToken);

        if (hostTenant is null || hostTenant.Id != ticket.TenantId)
        {
            throw new DomainException(ErrorCodes.InvalidCredentials, "The challenge is not valid on this host.");
        }

        var user = await identity.FindByIdAsync(ticket.UserId, cancellationToken);

        if (user is null || !user.Active || user.MfaSecretEncrypted is not { Length: > 0 } encrypted)
        {
            throw new DomainException(ErrorCodes.InvalidCredentials, "The challenge is not valid.");
        }

        // S-07. Only the challenge the account still remembers can be exchanged, once.
        if (user.MfaChallengeId != ticket.TicketId)
        {
            throw new DomainException(ErrorCodes.InvalidCredentials, "The challenge is not valid.");
        }

        var now = clock.UtcNow;
        var step = totp.VerifyStep(protector.Unprotect(encrypted), code, now);

        if (step is null || !user.TryAcceptMfaStep(step.Value))
        {
            user.RegisterFailedAttempt(now);
            await identity.SaveAsync(user, null, cancellationToken);

            throw new DomainException(
                ErrorCodes.MfaCodeInvalid,
                "The verification code is not valid.",
                field: "code");
        }

        user.RegisterSuccessfulSignIn();
        var issued = sessions.Issue(user);
        await identity.SaveAsync(user, issued.RefreshTokenRecord, cancellationToken);

        return new SessionPair(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds);
    }
}
