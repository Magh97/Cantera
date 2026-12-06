using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Security;

/// <summary>
/// NOT-03. AES-256-GCM with a random nonce per write. The key is derived once from the configured
/// secret; nothing here is stored in the row, and the payload carries nonce and tag so a tampered
/// ciphertext fails to open instead of decrypting into a different password.
///
/// V2-025. The primary key protects new values; the previous keys only open what they wrote, so a
/// rotation reads the old rows without a downtime and every next write moves to the new key.
/// </summary>
public sealed class AesSecretProtector : ISecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _primary;
    private readonly IReadOnlyList<byte[]> _keys;

    public AesSecretProtector(string key, IEnumerable<string>? previousKeys = null)
    {
        _primary = Derive(key, "Secrets:Key or Auth:SigningKey");

        var keys = new List<byte[]> { _primary };

        foreach (var previous in previousKeys ?? [])
        {
            keys.Add(Derive(previous, "Secrets:PreviousKeys"));
        }

        _keys = keys;
    }

    public byte[] Protect(string secret)
    {
        var plaintext = Encoding.UTF8.GetBytes(secret ?? string.Empty);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_primary, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        return [.. nonce, .. tag, .. ciphertext];
    }

    public string Unprotect(byte[] payload)
    {
        if (payload is null || payload.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("The protected secret is malformed.");
        }

        var nonce = payload.AsSpan(0, NonceSize);
        var tag = payload.AsSpan(NonceSize, TagSize);
        var ciphertext = payload.AsSpan(NonceSize + TagSize);

        foreach (var key in _keys)
        {
            var plaintext = new byte[ciphertext.Length];

            try
            {
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(nonce, ciphertext, tag, plaintext);
                return Encoding.UTF8.GetString(plaintext);
            }
            catch (CryptographicException)
            {
                // Try the next key: a payload written before the rotation opens with its old key.
            }
        }

        throw new CryptographicException("The protected secret does not open with a configured key.");
    }

    private static byte[] Derive(string? key, string setting)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException($"{setting} is missing or shorter than 32 characters.");
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }
}
