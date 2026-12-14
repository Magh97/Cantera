using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Security;

/// <summary>
/// V2-011 and S-05. AES-GCM through <see cref="ISecretProtector"/> for the readable value and
/// HMAC-SHA-256 with a key from the same key ring for the deterministic check. A dump without the
/// key cannot test a candidate's identifier against the stored hash; a legacy SHA-256 hex row still
/// verifies once and is rewritten with the current key on the next successful access.
/// </summary>
public sealed class SensitiveData : ISensitiveData
{
    private const string HashPrefix = "h1:";
    private const string HashDomain = "cantera-identifier-v1:";

    private readonly ISecretProtector _protector;
    private readonly List<byte[]> _hashKeys;

    public SensitiveData(ISecretProtector protector, string key, IEnumerable<string>? previousKeys = null)
    {
        _protector = protector;
        _hashKeys = [DeriveKey(key)];

        foreach (var previous in previousKeys ?? [])
        {
            _hashKeys.Add(DeriveKey(previous));
        }
    }

    public string Protect(string value) =>
        Convert.ToBase64String(_protector.Protect(value ?? string.Empty));

    public string Reveal(string value) =>
        _protector.Unprotect(Convert.FromBase64String(value));

    public string Hash(string value) =>
        HashPrefix + Base64Url(Hmac(_hashKeys[0], value));

    public bool VerifyHash(string value, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        var text = value ?? string.Empty;

        if (storedHash.StartsWith(HashPrefix, StringComparison.Ordinal))
        {
            byte[] expected;

            try
            {
                expected = FromBase64Url(storedHash[HashPrefix.Length..]);
            }
            catch (FormatException)
            {
                return false;
            }

            foreach (var key in _hashKeys)
            {
                if (CryptographicOperations.FixedTimeEquals(Hmac(key, text), expected))
                {
                    return true;
                }
            }

            return false;
        }

        // Legacy row written before S-05: plain SHA-256 hex without a key.
        var legacy = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(legacy),
            Encoding.UTF8.GetBytes(storedHash.ToLowerInvariant()));
    }

    public bool NeedsHashUpgrade(string value, string storedHash) =>
        !string.Equals(Hash(value), storedHash, StringComparison.Ordinal);

    public string Mask(string value)
    {
        var text = value ?? string.Empty;

        return text.Length switch
        {
            <= 4 => "****",
            <= 8 => $"{text[..2]}****",
            _ => $"{text[..4]}****{text[^2..]}",
        };
    }

    private static byte[] Hmac(byte[] key, string value) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(HashDomain + (value ?? string.Empty)));

    private static byte[] DeriveKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException(
                "Secrets:Key or Auth:SigningKey is missing or shorter than 32 characters.");
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        var padding = (4 - base64.Length % 4) % 4;
        return Convert.FromBase64String(base64.PadRight(base64.Length + padding, '='));
    }
}
