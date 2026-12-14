using Cantera.Application.Abstractions;
using Cantera.Application.Licensing;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Tenancy;

namespace Cantera.Application.Iam.Oidc;

/// <summary>IAM-08. The identity the directory proved: subject, verified email and nothing else.</summary>
public sealed record OidcIdentity(string Subject, string Email, bool EmailVerified);

/// <summary>
/// IAM-08. The directory's two network steps. Building the authorize URL and exchanging the code are
/// the only places the installation talks to the provider, and the implementation validates the
/// identity token before this returns.
/// </summary>
public interface IOidcProvider
{
    Task<string> BuildAuthorizeUrlAsync(
        OidcConfiguration configuration,
        string redirectUri,
        string state,
        string nonce,
        string codeChallenge,
        CancellationToken cancellationToken);

    Task<OidcIdentity> ExchangeAsync(
        OidcConfiguration configuration,
        string redirectUri,
        string code,
        string codeVerifier,
        string nonce,
        CancellationToken cancellationToken);
}

/// <summary>The storage side of one directory trip: state, verifier, nonce and the one-time ticket.</summary>
public interface IOidcLoginStore
{
    Task CreateAsync(OidcLogin login, CancellationToken cancellationToken);

    Task<OidcLogin?> FindStateAsync(Guid state, CancellationToken cancellationToken);

    Task<bool> CompleteAsync(
        Guid state,
        Guid userId,
        string ticket,
        DateTimeOffset expiresAt,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<OidcLogin?> ConsumeTicketAsync(string ticket, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class OidcStatusHandler(ITenantSettings settings)
{
    public async Task<bool> HandleAsync(CancellationToken cancellationToken) =>
        await settings.ReadOidcAsync(cancellationToken) is not null;
}

/// <summary>
/// IAM-08. Start creates the state, the PKCE verifier and the nonce in one row and redirects to the
/// provider. A licence that blocks sign-in blocks this trip too.
/// </summary>
public sealed class StartOidcHandler(
    ITenantSettings settings,
    IOidcProvider provider,
    IOidcLoginStore store,
    ILicenseStatusReader license,
    IClock clock)
{
    public async Task<string> HandleAsync(string redirectUri, CancellationToken cancellationToken)
    {
        if (license.Read().BlocksSignIn)
        {
            throw new DomainException(
                ErrorCodes.LicenseInvalid,
                "The installation license is invalid or has expired.");
        }

        var configuration = await settings.ReadOidcAsync(cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.OidcNotConfigured,
                "This tenant has no directory configured.");

        var state = Guid.CreateVersion7();
        var verifier = Secret(32);
        var nonce = Secret(16);
        var now = clock.UtcNow;

        await store.CreateAsync(
            new OidcLogin
            {
                Id = state,
                CodeVerifier = verifier,
                Nonce = nonce,
                RedirectUri = redirectUri,
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(10),
            },
            cancellationToken);

        return await provider.BuildAuthorizeUrlAsync(
            configuration,
            redirectUri,
            state.ToString("D"),
            nonce,
            Pkce(verifier),
            cancellationToken);
    }

    internal static string Secret(int bytes) =>
        Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string Pkce(string verifier) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}

/// <summary>
/// IAM-08. The callback validates the state, asks the provider to verify the identity token, links
/// the account by its subject (or a verified email) and leaves a one-time ticket. It never puts a
/// session token in a URL.
/// </summary>
public sealed class CompleteOidcHandler(
    ITenantSettings settings,
    IOidcProvider provider,
    IOidcLoginStore store,
    IIdentityGateway identity,
    IClock clock)
{
    public async Task<string> HandleAsync(
        string? code, string? state, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code)
            || !Guid.TryParse(state, out var stateId))
        {
            throw new DomainException(ErrorCodes.OidcStateInvalid, "The directory response is incomplete.");
        }

        var now = clock.UtcNow;
        var login = await store.FindStateAsync(stateId, cancellationToken);

        if (login is null || login.CallbackAt is not null || login.ExpiresAt <= now)
        {
            throw new DomainException(ErrorCodes.OidcStateInvalid, "The directory response is no longer valid.");
        }

        var configuration = await settings.ReadOidcAsync(cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.OidcNotConfigured,
                "This tenant has no directory configured.");

        var identityFromProvider = await provider.ExchangeAsync(
            configuration,
            login.RedirectUri,
            code,
            login.CodeVerifier,
            login.Nonce,
            cancellationToken);

        var user = await identity.FindByExternalSubjectAsync(identityFromProvider.Subject, cancellationToken);

        if (user is null)
        {
            if (!identityFromProvider.EmailVerified || string.IsNullOrWhiteSpace(identityFromProvider.Email))
            {
                throw new DomainException(
                    ErrorCodes.OidcAccountNotFound,
                    "The directory did not prove an email this installation knows.");
            }

            user = await identity.FindByEmailAsync(
                identityFromProvider.Email.Trim().ToLowerInvariant(), cancellationToken);

            if (user is null)
            {
                throw new DomainException(
                    ErrorCodes.OidcAccountNotFound,
                    "No account in this tenant matches the directory identity.");
            }

            if (user.ExternalSubject is { Length: > 0 } linked
                && !string.Equals(linked, identityFromProvider.Subject, StringComparison.Ordinal))
            {
                throw new DomainException(
                    ErrorCodes.Conflict,
                    "The account is linked to another directory identity.");
            }

            user.ExternalSubject = identityFromProvider.Subject;
            await identity.SaveAsync(user, null, cancellationToken);
        }

        if (!user.Active)
        {
            throw new DomainException(ErrorCodes.InvalidCredentials, "The account is not active.");
        }

        var ticket = StartOidcHandler.Secret(32);
        var completed = await store.CompleteAsync(
            stateId, user.Id, ticket, now.AddMinutes(2), now, cancellationToken);

        if (!completed)
        {
            throw new DomainException(ErrorCodes.OidcStateInvalid, "The directory response was already used.");
        }

        return ticket;
    }
}

/// <summary>IAM-08. The ticket is single-use: consuming it is the only way a session is issued.</summary>
public sealed record OidcExchangeResult(
    SessionPair? Session,
    string? MfaChallenge,
    int? MfaExpiresIn);

public sealed class ExchangeOidcHandler(
    IOidcLoginStore store,
    IIdentityGateway identity,
    ISessionTokens sessions,
    IClock clock)
{
    public async Task<OidcExchangeResult> HandleAsync(string? ticket, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            throw new DomainException(ErrorCodes.OidcTicketInvalid, "The directory ticket is missing.");
        }

        var login = await store.ConsumeTicketAsync(ticket.Trim(), clock.UtcNow, cancellationToken);

        if (login?.UserId is not { } userId)
        {
            throw new DomainException(ErrorCodes.OidcTicketInvalid, "The directory ticket is not valid.");
        }

        var user = await identity.FindByIdAsync(userId, cancellationToken);

        if (user is null || !user.Active)
        {
            throw new DomainException(ErrorCodes.InvalidCredentials, "The account is not active.");
        }

        // IAM-09 over the directory: a local factor still applies. The directory proves the first
        // step; the TOTP proves the second on the same challenge flow as a password sign-in.
        if (user.MfaSecretEncrypted is { Length: > 0 })
        {
            var ticketForCode = sessions.IssueMfaChallenge(user);
            user.BeginMfaChallenge(ticketForCode.Id);
            await identity.SaveAsync(user, null, cancellationToken);
            return new OidcExchangeResult(null, ticketForCode.Token, ticketForCode.ExpiresInSeconds);
        }

        var issued = sessions.Issue(user);
        await identity.SaveAsync(user, issued.RefreshTokenRecord, cancellationToken);

        return new OidcExchangeResult(
            new SessionPair(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds),
            null,
            null);
    }
}
