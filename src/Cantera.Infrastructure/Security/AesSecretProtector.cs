using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Security;

/// <summary>
/// NOT-03. AES-256-GCM with a random nonce per write. The key is derived once from the configured
/// secret; nothing here is stored in the row, and the payload carries nonce and tag so a tampered
/// ciphertext fails to open instead of decrypting into a different password.
/// </summary>
public sealed class AesSecretProtector : ISecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public AesSecretProtector(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException(
                "Secrets:Key or Auth:SigningKey is missing or shorter than 32 characters.");
        }

        _key = SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }

    public byte[] Protect(string secret)
    {
        var plaintext = Encoding.UTF8.GetBytes(secret ?? string.Empty);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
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
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);

        return Encoding.UTF8.GetString(plaintext);
    }
}
