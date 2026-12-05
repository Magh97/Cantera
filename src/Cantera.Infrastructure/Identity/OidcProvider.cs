using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Cantera.Application.Iam.Oidc;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// IAM-08. The real directory: discovery, the authorization URL with PKCE, the code exchange and the
/// identity-token validation against the provider's keys. Discovery and keys are cached for ten
/// minutes; a provider that does not answer is a 502 with a code, never a stack trace at the login.
/// </summary>
public sealed class OidcProvider : IOidcProvider
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly ConcurrentDictionary<string, (OidcMetadata Metadata, DateTimeOffset Expires)> MetadataCache = new();
    private static readonly ConcurrentDictionary<string, (IReadOnlyList<SecurityKey> Keys, DateTimeOffset Expires)> KeyCache = new();
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public async Task<string> BuildAuthorizeUrlAsync(
        OidcConfiguration configuration,
        string redirectUri,
        string state,
        string nonce,
        string codeChallenge,
        CancellationToken cancellationToken)
    {
        var metadata = await MetadataAsync(configuration.Issuer, cancellationToken);

        var query = new Dictionary<string, string>
        {
            ["client_id"] = configuration.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = redirectUri,
            ["scope"] = "openid email profile",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
        };

        var separator = metadata.AuthorizationEndpoint.Contains('?', StringComparison.Ordinal) ? '&' : '?';

        return metadata.AuthorizationEndpoint
            + separator
            + string.Join('&', query.Select(pair =>
                $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
    }

    public async Task<OidcIdentity> ExchangeAsync(
        OidcConfiguration configuration,
        string redirectUri,
        string code,
        string codeVerifier,
        string nonce,
        CancellationToken cancellationToken)
    {
        var metadata = await MetadataAsync(configuration.Issuer, cancellationToken);

        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = configuration.ClientId,
            ["code_verifier"] = codeVerifier,
        };

        if (configuration.Secret is { Length: > 0 } secret)
        {
            form["client_secret"] = secret;
        }

        string idToken;

        try
        {
            using var response = await Http.PostAsync(
                metadata.TokenEndpoint,
                new FormUrlEncodedContent(form),
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new DomainException(
                    ErrorCodes.OidcProviderError,
                    $"The directory refused the code exchange ({(int)response.StatusCode}).");
            }

            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            idToken = payload.RootElement.TryGetProperty("id_token", out var token) ? token.GetString() ?? string.Empty : string.Empty;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DomainException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory could not be reached.");
        }

        if (idToken.Length == 0)
        {
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory answered without an identity token.");
        }

        var keys = await KeysAsync(metadata.JwksUri, cancellationToken);

        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(
            idToken,
            new TokenValidationParameters
            {
                ValidIssuer = metadata.Issuer,
                ValidAudience = configuration.ClientId,
                IssuerSigningKeys = keys,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(60),
            });

        if (!validation.IsValid)
        {
            throw new DomainException(ErrorCodes.OidcStateInvalid, "The directory token is not valid.");
        }

        var claims = validation.Claims;
        var subject = claims.TryGetValue("sub", out var subjectValue) ? subjectValue?.ToString() : null;
        var email = claims.TryGetValue("email", out var emailValue) ? emailValue?.ToString() : null;
        var nonceClaim = claims.TryGetValue("nonce", out var nonceValue) ? nonceValue?.ToString() : null;
        var verified = claims.TryGetValue("email_verified", out var verifiedValue)
            && bool.TryParse(verifiedValue?.ToString(), out var parsed)
            && parsed;

        if (string.IsNullOrWhiteSpace(subject)
            || !string.Equals(nonceClaim, nonce, StringComparison.Ordinal))
        {
            throw new DomainException(ErrorCodes.OidcStateInvalid, "The directory token does not match this sign-in.");
        }

        return new OidcIdentity(subject, email ?? string.Empty, verified);
    }

    private static async Task<OidcMetadata> MetadataAsync(string issuer, CancellationToken cancellationToken)
    {
        var key = issuer.TrimEnd('/');

        if (MetadataCache.TryGetValue(key, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Metadata;
        }

        try
        {
            var document = await Http.GetFromJsonAsync<JsonElement>(
                key + "/.well-known/openid-configuration", cancellationToken);

            string Required(string name) =>
                document.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text
                    ? text
                    : throw new DomainException(ErrorCodes.OidcProviderError, $"The directory discovery has no {name}.");

            var metadata = new OidcMetadata(
                document.TryGetProperty("issuer", out var declared) ? declared.GetString() ?? key : key,
                Required("authorization_endpoint"),
                Required("token_endpoint"),
                Required("jwks_uri"));

            MetadataCache[key] = (metadata, DateTimeOffset.UtcNow.Add(Lifetime));
            return metadata;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DomainException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory discovery could not be read.");
        }
    }

    private static async Task<IReadOnlyList<SecurityKey>> KeysAsync(string jwksUri, CancellationToken cancellationToken)
    {
        if (KeyCache.TryGetValue(jwksUri, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Keys;
        }

        try
        {
            using var response = await Http.GetAsync(jwksUri, cancellationToken);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var keys = new JsonWebKeySet(json).GetSigningKeys().ToList();
            KeyCache[jwksUri] = (keys, DateTimeOffset.UtcNow.Add(Lifetime));
            return keys;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory keys could not be read.");
        }
    }

    private sealed record OidcMetadata(
        string Issuer,
        string AuthorizationEndpoint,
        string TokenEndpoint,
        string JwksUri);
}
