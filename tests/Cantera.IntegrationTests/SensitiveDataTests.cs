using System.Security.Cryptography;
using Cantera.Infrastructure.Security;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-025. The key ring reads what the previous key wrote and protects with the new one; the
/// sensitive helper never returns the clear value in a mask and hashes deterministically.
/// </summary>
public sealed class SensitiveDataTests
{
    private const string OldKey = "old-rotation-key-0123456789abcdef";
    private const string NewKey = "new-rotation-key-0123456789abcdef";

    [Fact]
    public void A_rotated_key_reads_the_old_payload_and_protects_with_the_new_one()
    {
        var old = new AesSecretProtector(OldKey);
        var payload = old.Protect("GALM900515HDFRZSA1");

        var rotated = new AesSecretProtector(NewKey, [OldKey]);
        Assert.Equal("GALM900515HDFRZSA1", rotated.Unprotect(payload));

        var fresh = rotated.Protect("GALM900515HDFRZSA1");
        Assert.Throws<CryptographicException>(() => old.Unprotect(fresh));
    }

    [Fact]
    public void The_mask_and_the_hash_never_return_the_clear_value()
    {
        var sensitive = new SensitiveData(new AesSecretProtector(OldKey));

        Assert.Equal("GALM****A1", sensitive.Mask("GALM900515HDFRZSA1"));
        Assert.Equal("1234****01", sensitive.Mask("12345678901"));
        Assert.Equal("****", sensitive.Mask("ABC"));

        var hash = sensitive.Hash("GALM900515HDFRZSA1");
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, sensitive.Hash("GALM900515HDFRZSA1"));
        Assert.DoesNotContain("GALM900515", hash, StringComparison.Ordinal);
    }
}
