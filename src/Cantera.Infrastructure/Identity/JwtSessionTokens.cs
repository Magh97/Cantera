using Cantera.Application.Abstractions;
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
        var key = configuration["Auth:SigningKey"];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException(
                "Auth:SigningKey is missing or shorter than 32 characters. Set Auth__SigningKey on the host.");
        }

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

    private static int ReadInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
