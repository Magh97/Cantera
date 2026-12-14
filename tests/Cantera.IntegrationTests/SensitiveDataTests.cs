using System.Security.Cryptography;
using System.Text;
using Cantera.Infrastructure.Security;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-025 and S-05. The key ring reads what the previous key wrote and protects with the new one;
/// the sensitive helper never returns the clear value in a mask and hashes with a keyed HMAC so a
/// dump without the key cannot test a candidate's CURP against the stored value.
/// </summary>
public sealed class SensitiveDataTests
{
    private const string OldKey = "old-rotation-key-0123456789abcdef";
    private const string NewKey = "new-rotation-key-0123456789abcdef";
    private const string Curp = "GALM900515HDFRZSA1";

    [Fact]
    public void A_rotated_key_reads_the_old_payload_and_protects_with_the_new_one()
    {
        var old = new AesSecretProtector(OldKey);
        var payload = old.Protect(Curp);

        var rotated = new AesSecretProtector(NewKey, [OldKey]);
        Assert.Equal(Curp, rotated.Unprotect(payload));

        var fresh = rotated.Protect(Curp);
        Assert.Throws<CryptographicException>(() => old.Unprotect(fresh));
    }

    [Fact]
    public void The_mask_and_the_hash_never_return_the_clear_value()
    {
        var sensitive = new SensitiveData(new AesSecretProtector(OldKey), OldKey);

        Assert.Equal("GALM****A1", sensitive.Mask(Curp));
        Assert.Equal("1234****01", sensitive.Mask("12345678901"));
        Assert.Equal("****", sensitive.Mask("ABC"));

        var hash = sensitive.Hash(Curp);
        Assert.StartsWith("h1:", hash, StringComparison.Ordinal);
        Assert.True(hash.Length <= 64);
        Assert.Equal(hash, sensitive.Hash(Curp));
        Assert.DoesNotContain("GALM900515", hash, StringComparison.Ordinal);
        Assert.True(sensitive.VerifyHash(Curp, hash));
        Assert.False(sensitive.VerifyHash("GALM900515HDFRZSA2", hash));
        Assert.False(sensitive.NeedsHashUpgrade(Curp, hash));
    }

    [Fact]
    public void A_hash_made_with_another_key_does_not_verify_and_an_old_key_hash_does()
    {
        var old = new SensitiveData(new AesSecretProtector(OldKey), OldKey);
        var other = new SensitiveData(new AesSecretProtector(NewKey), NewKey);
        var rotated = new SensitiveData(new AesSecretProtector(NewKey, [OldKey]), NewKey, [OldKey]);
        var hash = old.Hash(Curp);

        Assert.False(other.VerifyHash(Curp, hash));
        Assert.True(rotated.VerifyHash(Curp, hash));
        Assert.True(rotated.NeedsHashUpgrade(Curp, hash));
    }

    [Fact]
    public void A_legacy_sha256_hash_still_verifies_and_asks_to_be_upgraded()
    {
        var sensitive = new SensitiveData(new AesSecretProtector(NewKey), NewKey);
        var legacy = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Curp)));

        Assert.True(sensitive.VerifyHash(Curp, legacy));
        Assert.False(sensitive.VerifyHash("GALM900515HDFRZSA2", legacy));
        Assert.True(sensitive.NeedsHashUpgrade(Curp, legacy));
    }
}
