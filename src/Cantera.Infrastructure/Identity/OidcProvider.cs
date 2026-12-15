using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Cantera.Application.Iam.Oidc;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// IAM-08 and S-09. The real directory: discovery, the authorization URL with PKCE, the code exchange
/// and the identity-token validation against the provider's keys. Every fetched URL goes through
/// <see cref="OidcEndpointPolicy"/> first (https, no private/metadata addresses, no redirects), the
/// response is size-capped and the discovery issuer has to match the configured issuer. Discovery
/// and keys are cached for ten minutes; a provider that does not answer is a 502 with a code, never
/// a stack trace at the login.
/// </summary>
public sealed class OidcProvider : IOidcProvider
{
    private const int MaxJsonBytes = 1_048_576;

    private readonly OidcEndpointPolicy _policy;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, (OidcMetadata Metadata, DateTimeOffset Expires)> _metadataCache = new();
    private readonly ConcurrentDictionary<string, (IReadOnlyList<SecurityKey> Keys, DateTimeOffset Expires)> _keyCache = new();
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public OidcProvider(OidcEndpointPolicy policy)
        : this(policy, CreateHttpClient())
    {
    }

    public OidcProvider(OidcEndpointPolicy policy, HttpClient http)
    {
        _policy = policy;
        _http = http;
    }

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
            var tokenUri = await _policy.ValidateAsync(metadata.TokenEndpoint, cancellationToken);
            using var response = await _http.PostAsync(
                tokenUri,
                new FormUrlEncodedContent(form),
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new DomainException(
                    ErrorCodes.OidcProviderError,
                    $"The directory refused the code exchange ({(int)response.StatusCode}).");
            }

            var body = await ReadLimitedAsync(response.Content, cancellationToken);
            using var payload = JsonDocument.Parse(body);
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

    private async Task<OidcMetadata> MetadataAsync(string issuer, CancellationToken cancellationToken)
    {
        var key = issuer.Trim().TrimEnd('/');

        if (_metadataCache.TryGetValue(key, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Metadata;
        }

        try
        {
            var discovery = await _policy.ValidateAsync(key + "/.well-known/openid-configuration", cancellationToken);
            using var document = await GetJsonAsync(discovery, cancellationToken);

            string Required(string name) =>
                document.RootElement.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text
                    ? text
                    : throw new DomainException(ErrorCodes.OidcProviderError, $"The directory discovery has no {name}.");

            var declaredIssuer = Required("issuer");

            if (!string.Equals(declaredIssuer.Trim().TrimEnd('/'), key, StringComparison.Ordinal))
            {
                throw new DomainException(
                    ErrorCodes.OidcProviderError,
                    "The directory discovery issuer does not match the configured issuer.");
            }

            var authorization = await _policy.ValidateAsync(Required("authorization_endpoint"), cancellationToken);
            var token = await _policy.ValidateAsync(Required("token_endpoint"), cancellationToken);
            var jwks = await _policy.ValidateAsync(Required("jwks_uri"), cancellationToken);

            var metadata = new OidcMetadata(
                declaredIssuer.Trim().TrimEnd('/'),
                authorization.ToString(),
                token.ToString(),
                jwks.ToString());

            _metadataCache[key] = (metadata, DateTimeOffset.UtcNow.Add(Lifetime));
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

    private async Task<IReadOnlyList<SecurityKey>> KeysAsync(string jwksUri, CancellationToken cancellationToken)
    {
        if (_keyCache.TryGetValue(jwksUri, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Keys;
        }

        try
        {
            var uri = await _policy.ValidateAsync(jwksUri, cancellationToken);
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new DomainException(
                    ErrorCodes.OidcProviderError,
                    $"The directory keys answered {(int)response.StatusCode}.");
            }

            var json = await ReadLimitedAsync(response.Content, cancellationToken);
            var keys = new JsonWebKeySet(json).GetSigningKeys().ToList();
            _keyCache[jwksUri] = (keys, DateTimeOffset.UtcNow.Add(Lifetime));
            return keys;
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
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory keys could not be read.");
        }
    }

    private async Task<JsonDocument> GetJsonAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new DomainException(
                ErrorCodes.OidcProviderError,
                $"The directory discovery answered {(int)response.StatusCode}.");
        }

        var body = await ReadLimitedAsync(response.Content, cancellationToken);

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory discovery is not valid JSON.");
        }
    }

    private static async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } declared && declared > MaxJsonBytes)
        {
            throw new DomainException(ErrorCodes.OidcProviderError, "The directory response is too large.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;

        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxJsonBytes)
            {
                throw new DomainException(ErrorCodes.OidcProviderError, "The directory response is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            MaxConnectionsPerServer = 4,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };

        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
    }

    private sealed record OidcMetadata(
        string Issuer,
        string AuthorizationEndpoint,
        string TokenEndpoint,
        string JwksUri);
}
