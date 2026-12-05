using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cantera.IntegrationTests;

/// <summary>
/// TEN-05 fixtures. The vendor's private key is not in the repository, so the tests mint their own
/// P-256 pair and point the API at its public half through <c>License:PublicKey</c>. Every helper
/// writes a fresh file: a test that tampers with one must not change another's licence.
/// </summary>
internal sealed class LicenseSigner : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

    public string Write(string path, string tenant, DateOnly issued, DateOnly expires, int seats = 25)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            key = Guid.NewGuid().ToString("N"),
            tenant,
            seats,
            issuedOn = issued.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            expiresOn = expires.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });

        var signature = _key.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        File.WriteAllText(
            path,
            JsonSerializer.Serialize(new
            {
                payload = Convert.ToBase64String(payload),
                signature = Convert.ToBase64String(signature),
            }));

        return path;
    }

    public void Dispose() => _key.Dispose();
}

internal static class TestLicense
{
    private static readonly LicenseSigner Signer = new();

    public static string PublicKey => Signer.PublicKey;

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>The licence every API test runs under: one day old, two years left.</summary>
    public static string ValidPath { get; } = Create("login", Today.AddDays(-1), Today.AddYears(2));

    public static string Create(string tenant, DateOnly issued, DateOnly expires, int seats = 25) =>
        Signer.Write(NewPath(), tenant, issued, expires, seats);

    public static string MissingPath() => NewPath();

    /// <summary>Re-encodes the payload with another seat count and keeps the old signature.</summary>
    public static void Tamper(string path) => File.WriteAllText(path, TamperText(File.ReadAllText(path)));

    public static string TamperText(string document)
    {
        var envelope = JsonNode.Parse(document)!;
        var payloadText = Encoding.UTF8.GetString(
            Convert.FromBase64String(envelope["payload"]!.GetValue<string>()));
        var payload = JsonNode.Parse(payloadText)!;
        payload["seats"] = 9_999;

        envelope["payload"] = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload));
        return envelope.ToJsonString();
    }

    private static string NewPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "cantera-licenses");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"license-{Guid.NewGuid():N}.json");
    }
}
