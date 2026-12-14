using Cantera.Infrastructure.Identity;

namespace Cantera.IntegrationTests;

/// <summary>
/// IAM-09. The RFC 6238 vectors with six digits, the window that forgives a phone a step off, and
/// the shape of the secret the enrollment hands out.
/// </summary>
public sealed class TotpTests
{
    private const string RfcSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    private readonly Totp _totp = new();

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1_111_111_109, "081804")]
    [InlineData(1_234_567_890, "005924")]
    public void The_rfc_vectors_match(long unixTime, string expected)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(unixTime);

        Assert.True(_totp.Verify(RfcSecret, expected, at));
        Assert.Equal(expected, TestTotp.Code(RfcSecret, at));
    }

    [Fact]
    public void The_window_accepts_one_step_on_either_side_and_nothing_further()
    {
        var code = TestTotp.Code(RfcSecret, DateTimeOffset.FromUnixTimeSeconds(59));

        Assert.True(_totp.Verify(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(59)));
        Assert.True(_totp.Verify(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(89)));
        Assert.Equal(1, _totp.VerifyStep(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(89)));
        Assert.True(_totp.Verify(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(29)));
        Assert.Equal(1, _totp.VerifyStep(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(29)));
        Assert.False(_totp.Verify(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(95)));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    [InlineData("")]
    public void A_malformed_code_is_refused(string code)
    {
        Assert.False(_totp.Verify(RfcSecret, code, DateTimeOffset.FromUnixTimeSeconds(59)));
    }

    [Fact]
    public void An_enrollment_secret_is_base32_and_verifies_its_own_code()
    {
        var secret = _totp.CreateSecret();
        var at = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        Assert.Equal(32, secret.Length);
        Assert.All(secret, character => Assert.Contains(character, "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"));

        Assert.True(_totp.Verify(secret, TestTotp.Code(secret, at), at));
    }

    [Fact]
    public void The_otpauth_uri_carries_issuer_secret_and_parameters()
    {
        var uri = _totp.OtpauthUri("Cantera", "ana@acme.test", RfcSecret);

        Assert.StartsWith("otpauth://totp/Cantera%3Aana%40acme.test?", uri, StringComparison.Ordinal);
        Assert.Contains($"secret={RfcSecret}", uri, StringComparison.Ordinal);
        Assert.Contains("issuer=Cantera", uri, StringComparison.Ordinal);
        Assert.Contains("digits=6", uri, StringComparison.Ordinal);
        Assert.Contains("period=30", uri, StringComparison.Ordinal);
    }
}
