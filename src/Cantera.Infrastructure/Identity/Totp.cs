using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Mfa;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// RFC 6238 with SHA-1, six digits and a thirty-second step, the defaults every authenticator app
/// assumes. The secret is 160 random bits encoded in base32; the window accepts one step on either
/// side, because a phone clock a few seconds off is the normal case, not an attack.
/// </summary>
public sealed class Totp : ITotp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int Digits = 6;
    private const int StepSeconds = 30;
    private const int SecretBytes = 20;

    public string CreateSecret() => Base32Encode(RandomNumberGenerator.GetBytes(SecretBytes));

    public bool Verify(string secret, string? code, DateTimeOffset now) =>
        VerifyStep(secret, code, now) is not null;

    public long? VerifyStep(string secret, string? code, DateTimeOffset now)
    {
        var trimmed = (code ?? string.Empty).Trim();

        if (trimmed.Length != Digits || !trimmed.All(char.IsAsciiDigit))
        {
            return null;
        }

        var key = Base32Decode(secret);

        if (key.Length == 0)
        {
            return null;
        }

        var step = now.ToUnixTimeSeconds() / StepSeconds;

        // The current step is tried first; the neighbouring steps forgive a phone clock a few
        // seconds off. Returning the matched step lets the caller reject a replay.
        foreach (var offset in new[] { 0, -1, 1 })
        {
            var candidate = step + offset;

            if (FixedEquals(Compute(key, candidate), trimmed))
            {
                return candidate;
            }
        }

        return null;
    }

    public string OtpauthUri(string issuer, string account, string secret)
    {
        var label = Uri.EscapeDataString($"{issuer}:{account}");

        return $"otpauth://totp/{label}?secret={secret}&issuer={Uri.EscapeDataString(issuer)}"
            + $"&algorithm=SHA1&digits={Digits}&period={StepSeconds}";
    }

    [global::System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "CA5350",
        Justification = "RFC 6238 authenticator apps default to SHA-1; the code is a six-digit window, not a signature.")]
    private static string Compute(byte[] key, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        global::System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(key, counter, hash);

        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];

        return (binary % 1_000_000).ToString("D6", global::System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool FixedEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));

    private static string Base32Encode(byte[] bytes)
    {
        var output = new StringBuilder((bytes.Length * 8 + 4) / 5);

        var buffer = 0;
        var bits = 0;

        foreach (var value in bytes)
        {
            buffer = (buffer << 8) | value;
            bits += 8;

            while (bits >= 5)
            {
                output.Append(Alphabet[(buffer >> (bits - 5)) & 0x1f]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            output.Append(Alphabet[(buffer << (5 - bits)) & 0x1f]);
        }

        return output.ToString();
    }

    private static byte[] Base32Decode(string value)
    {
        var cleaned = value.Trim().TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>(cleaned.Length * 5 / 8);

        var buffer = 0;
        var bits = 0;

        foreach (var character in cleaned)
        {
            var index = Alphabet.IndexOf(character, StringComparison.Ordinal);

            if (index < 0)
            {
                return [];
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
