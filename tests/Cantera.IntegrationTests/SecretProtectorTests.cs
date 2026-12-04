using System.Security.Cryptography;
using Cantera.Infrastructure.Security;

namespace Cantera.IntegrationTests;

/// <summary>
/// NOT-03. The secret written to `smtp_secret_enc` round-trips, and a payload changed after the
/// fact fails to open rather than decrypting into a different password.
/// </summary>
public sealed class SecretProtectorTests
{
    private const string Key = "integration-secret-key-0123456789abcdef";

    [Fact]
    public void A_secret_round_trips_through_the_protector()
    {
        var protector = new AesSecretProtector(Key);
        var payload = protector.Protect("smtp-password");

        Assert.NotEqual("smtp-password", Convert.ToBase64String(payload));
        Assert.Equal("smtp-password", protector.Unprotect(payload));
    }

    [Fact]
    public void A_tampered_payload_does_not_open()
    {
        var protector = new AesSecretProtector(Key);
        var payload = protector.Protect("smtp-password");

        payload[^1] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(payload));
    }

    [Fact]
    public void A_short_key_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new AesSecretProtector("short"));
    }
}
