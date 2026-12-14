using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Storage;

namespace Cantera.Infrastructure.Storage;

/// <summary>
/// S-01. AES-256-GCM with a random nonce per write and a key derived per tenant from the same
/// key ring that protects the secrets (Secrets:Key plus Secrets:PreviousKeys). The payload layout
/// is <c>CTF1 | nonce(12) | tag(16) | ciphertext</c>, so an old plaintext file without the magic
/// stays readable while new files are encrypted.
/// </summary>
public sealed class AesFileCipher : IFileCipher
{
    private static readonly byte[] Magic = "CTF1"u8.ToArray();
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly List<byte[]> _masterKeys;
    private readonly ConcurrentDictionary<string, byte[]> _derived = new();

    public AesFileCipher(string key, IEnumerable<string>? previousKeys = null)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
        {
            throw new InvalidOperationException("Secrets:Key or Auth:SigningKey is missing or shorter than 32 characters.");
        }

        var keys = new List<byte[]> { SHA256.HashData(Encoding.UTF8.GetBytes(key)) };

        foreach (var previous in previousKeys ?? [])
        {
            if (string.IsNullOrWhiteSpace(previous) || previous.Length < 32)
            {
                throw new InvalidOperationException("Secrets:PreviousKeys contains a key shorter than 32 characters.");
            }

            keys.Add(SHA256.HashData(Encoding.UTF8.GetBytes(previous)));
        }

        _masterKeys = keys;
    }

    public byte[] Protect(byte[] plaintext, string storageKey, Guid? tenantId)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(Derive(0, tenantId), TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(storageKey, tenantId));

        return [.. Magic, .. nonce, .. tag, .. ciphertext];
    }

    public byte[] Reveal(byte[] stored, string storageKey, Guid? tenantId)
    {
        if (stored is null || stored.Length < Magic.Length)
        {
            throw new CryptographicException("The stored file is malformed.");
        }

        if (!stored.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            // A file written before encryption existed: keep it readable so an upgrade does not
            // break an installation that already has CVs or contracts on disk.
            return stored;
        }

        if (stored.Length < Magic.Length + NonceSize + TagSize)
        {
            throw new CryptographicException("The stored file is malformed.");
        }

        var nonce = stored.AsSpan(Magic.Length, NonceSize);
        var tag = stored.AsSpan(Magic.Length + NonceSize, TagSize);
        var ciphertext = stored.AsSpan(Magic.Length + NonceSize + TagSize);
        var associated = AssociatedData(storageKey, tenantId);

        for (var index = 0; index < _masterKeys.Count; index++)
        {
            var plaintext = new byte[ciphertext.Length];

            try
            {
                using var aes = new AesGcm(Derive(index, tenantId), TagSize);
                aes.Decrypt(nonce, ciphertext, tag, plaintext, associated);
                return plaintext;
            }
            catch (CryptographicException)
            {
                // Try the previous key: a file written before a rotation still opens.
            }
        }

        throw new CryptographicException("The stored file does not open with a configured key.");
    }

    private byte[] Derive(int keyIndex, Guid? tenantId)
    {
        var tenant = tenantId?.ToString("N") ?? "single";
        var cacheKey = $"{keyIndex}:{tenant}";

        return _derived.GetOrAdd(
            cacheKey,
            _ => HMACSHA256.HashData(
                _masterKeys[keyIndex],
                Encoding.UTF8.GetBytes($"cantera-file-v1:{tenant}")));
    }

    private static byte[] AssociatedData(string storageKey, Guid? tenantId) =>
        Encoding.UTF8.GetBytes($"cantera-file:{tenantId?.ToString("N") ?? "single"}:{storageKey}");
}
