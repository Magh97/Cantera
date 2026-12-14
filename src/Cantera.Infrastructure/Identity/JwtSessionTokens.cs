using Cantera.Application.Abstractions;
using Cantera.Application.Mfa;
using Cantera.Domain.Iam;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// Issues the pair the contract declares: a bearer JWT for eight hours and an opaque
/// refresh token whose hash is what the database keeps. The raw refresh token leaves
/// once and never again, so a stolen dump is not a set of live sessions.
/// </summary>
public sealed class JwtSessionTokens(IConfiguration configuration, IClock clock) : ISessionTokens
{
    private const int RefreshTokenBytes = 32;

    public IssuedSession Issue(UserAccount user, Guid? familyId = null)
    {
        var key = SigningKey();

        var minutes = ReadInt(configuration["Auth:AccessTokenMinutes"], 480);
        var days = ReadInt(configuration["Auth:RefreshTokenDays"], 30);
        var now = clock.UtcNow;
        var family = familyId ?? Guid.CreateVersion7();

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = configuration["Auth:Issuer"] ?? "cantera",
            Audience = configuration["Auth:Audience"] ?? "cantera-api",
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddMinutes(minutes).UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", user.Id.ToString("D")),
                new Claim("tenant_id", user.TenantId.ToString("D")),
                new Claim("email", user.Email),
                new Claim("name", user.FullName),
                // The session family: sign-out revokes this one, not every device the user has.
                new Claim("sid", family.ToString("D")),
                // Each token is individually identifiable: two issued in the same second are
                // otherwise byte-identical, and a log line with a jti can name the one presented.
                new Claim("jti", Guid.CreateVersion7().ToString("D")),
            ]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                SecurityAlgorithms.HmacSha256),
        };

        var accessToken = new JsonWebTokenHandler().CreateToken(descriptor);
        var refreshToken = Base64Url(RandomNumberGenerator.GetBytes(RefreshTokenBytes));

        var record = new RefreshToken
        {
            TenantId = user.TenantId,
            UserId = user.Id,
            TokenHash = Hash(refreshToken),
            FamilyId = family,
            ExpiresAt = now.AddDays(days),
        };

        return new IssuedSession(accessToken, minutes * 60, refreshToken, record);
    }

    /// <summary>The hash is what identifies a refresh token; the raw value is never stored.</summary>
    public string Hash(string refreshToken) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    public IssuedTicket IssueMfaEnrollment(UserAccount user) => Ticket(user, MfaScopes.Enrollment, 10);

    public IssuedTicket IssueMfaChallenge(UserAccount user) => Ticket(user, MfaScopes.Challenge, 5);

    public async Task<MfaTicketClaims?> ValidateMfaTicketAsync(string? token, string scope)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var parameters = TicketValidation();
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);

        if (!result.IsValid
            || !result.Claims.TryGetValue("scope", out var actual)
            || !string.Equals(actual?.ToString(), scope, StringComparison.Ordinal)
            || !Guid.TryParse(result.Claims["sub"]?.ToString(), out var userId)
            || !Guid.TryParse(result.Claims["tenant_id"]?.ToString(), out var tenantId)
            || !Guid.TryParse(result.Claims["jti"]?.ToString(), out var ticketId))
        {
            return null;
        }

        return new MfaTicketClaims(userId, tenantId, ticketId);
    }

    /// <summary>
    /// V2-013. A twelve-hour bearer for one candidate, with the portal audience. It is not an
    /// account token: no email, no roles and no refresh; the portal guard is the only reader.
    /// </summary>
    public IssuedPortalSession IssuePortal(Guid candidateId, Guid tenantId, Guid? accessId = null)
    {
        var minutes = ReadInt(configuration["Portal:SessionMinutes"], 720);
        var now = clock.UtcNow;

        var claims = new List<Claim>
        {
            new("sub", candidateId.ToString("D")),
            new("tenant_id", tenantId.ToString("D")),
            new("scope", PortalScope),
            new("jti", Guid.CreateVersion7().ToString("D")),
        };

        // S-06. Production signs the link's access id; reissuing the link changes it and the old
        // token stops matching the identity row. The optional parameter keeps test helpers that
        // mint a bare portal token working (those tokens carry no access id).
        if (accessId is { } id && id != Guid.Empty)
        {
            claims.Add(new Claim("access_id", id.ToString("D")));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = configuration["Auth:Issuer"] ?? "cantera",
            Audience = PortalAudience(),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddMinutes(minutes).UtcDateTime,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey())),
                SecurityAlgorithms.HmacSha256),
        };

        return new IssuedPortalSession(new JsonWebTokenHandler().CreateToken(descriptor), minutes * 60);
    }

    public async Task<PortalTicketClaims?> ValidatePortalAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = configuration["Auth:Issuer"] ?? "cantera",
            ValidateAudience = true,
            ValidAudience = PortalAudience(),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey())),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);

        if (!result.IsValid
            || !result.Claims.TryGetValue("scope", out var scope)
            || !string.Equals(scope?.ToString(), PortalScope, StringComparison.Ordinal)
            || !Guid.TryParse(result.Claims["sub"]?.ToString(), out var candidateId)
            || !Guid.TryParse(result.Claims["tenant_id"]?.ToString(), out var tenantId))
        {
            return null;
        }

        var accessId = Guid.Empty;
        if (result.Claims.TryGetValue("access_id", out var rawAccess)
            && Guid.TryParse(rawAccess?.ToString(), out var parsedAccess))
        {
            accessId = parsedAccess;
        }

        return new PortalTicketClaims(candidateId, tenantId, accessId);
    }

    private TokenValidationParameters TicketValidation() => new()
    {
        ValidateIssuer = true,
        ValidIssuer = configuration["Auth:Issuer"] ?? "cantera",
        ValidateAudience = true,
        ValidAudience = configuration["Auth:Audience"] ?? "cantera-api",
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey())),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
    };

    private string PortalAudience() => configuration["Auth:PortalAudience"] ?? "cantera-portal";

    private const string PortalScope = "portal";

    private IssuedTicket Ticket(UserAccount user, string scope, int minutes)
    {
        var now = clock.UtcNow;
        var id = Guid.CreateVersion7();

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = configuration["Auth:Issuer"] ?? "cantera",
            Audience = configuration["Auth:Audience"] ?? "cantera-api",
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddMinutes(minutes).UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", user.Id.ToString("D")),
                new Claim("tenant_id", user.TenantId.ToString("D")),
                // The scope is what makes this ticket useless as a session: the guard refuses it
                // everywhere except the two enrollment endpoints.
                new Claim("scope", scope),
                // S-07. The jti identifies the challenge the account has to still name.
                new Claim("jti", id.ToString("D")),
            ]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey())),
                SecurityAlgorithms.HmacSha256),
        };

        return new IssuedTicket(new JsonWebTokenHandler().CreateToken(descriptor), minutes * 60, id);
    }

    private string SigningKey()
    {
        var key = configuration["Auth:SigningKey"];

        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException(
                "Auth:SigningKey is missing or shorter than 32 characters. Set Auth__SigningKey on the host.");
        }

        return key;
    }

    private static int ReadInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
