using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Audit;

namespace Cantera.Infrastructure.Security;

/// <summary>
/// G4. HMAC-SHA-256 over <c>cantera-audit-digest-v1:</c> plus the canonical payload, keyed with
/// SHA-256 of <c>Secrets:Key</c> (or <c>Auth:SigningKey</c>) and the previous keys of the ring.
/// The signature is lowercase hex so any external tool can verify it without parsing an envelope.
/// </summary>
public sealed class HmacAuditDigestSigner : IAuditDigestSigner
{
    private const string Domain = "cantera-audit-digest-v1:";

    private readonly List<byte[]> _keys;

    public HmacAuditDigestSigner(string key, IEnumerable<string>? previousKeys = null)
    {
        _keys = [Derive(key)];

        foreach (var previous in previousKeys ?? [])
        {
            _keys.Add(Derive(previous));
        }
    }

    public string Sign(string payload) =>
        Convert.ToHexStringLower(Hmac(_keys[0], payload));

    public bool Verify(string payload, string signature)
    {
        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        byte[] expected;

        try
        {
            expected = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return false;
        }

        foreach (var key in _keys)
        {
            if (CryptographicOperations.FixedTimeEquals(Hmac(key, payload), expected))
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] Hmac(byte[] key, string payload) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(Domain + (payload ?? string.Empty)));

    private static byte[] Derive(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException(
                "Secrets:Key or Auth:SigningKey is missing or shorter than 32 characters.");
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }
}
