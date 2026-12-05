using System.Globalization;
using System.Security.Cryptography;

namespace Cantera.IntegrationTests;

/// <summary>The authenticator side of TOTP, so a test can produce the code the server expects.</summary>
internal static class TestTotp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security", "CA5350", Justification = "RFC 6238 authenticator apps default to SHA-1.")]
    public static string Code(string secret, DateTimeOffset at)
    {
        var key = Decode(secret);
        var step = at.ToUnixTimeSeconds() / 30;

        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(key, counter, hash);

        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];

        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static byte[] Decode(string secret)
    {
        var cleaned = secret.Trim().TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>(cleaned.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;

        foreach (var character in cleaned)
        {
            var index = Alphabet.IndexOf(character, StringComparison.Ordinal);

            if (index < 0)
            {
                throw new ArgumentException("The secret is not base32.", nameof(secret));
            }

            buffer = (buffer << 5) | index;
            bits += 5;

            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xff));
                bits -= 8;
            }
        }

        return [.. output];
    }
}
