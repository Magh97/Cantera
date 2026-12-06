using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Security;

/// <summary>
/// V2-011. SHA-256 for the deterministic check and AES-GCM through <see cref="ISecretProtector"/>
/// for the readable value. The hash is lowercase hex so two databases compare the same string.
/// </summary>
public sealed class SensitiveData(ISecretProtector protector) : ISensitiveData
{
    public string Protect(string value) =>
        Convert.ToBase64String(protector.Protect(value ?? string.Empty));

    public string Reveal(string value) =>
        protector.Unprotect(Convert.FromBase64String(value));

    public string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty)));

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
}
