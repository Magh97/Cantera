using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Licensing;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Licensing;

/// <summary>
/// TEN-05 and ADR-0005. The licence is an envelope of two base64 values: the payload bytes and
/// the signature over those exact bytes. Signing the bytes instead of a parsed object removes the
/// canonicalisation question, so a file signed by the vendor's tool verifies here without either
/// side having to agree on key order or whitespace.
///
/// A missing file is unlicensed, not invalid: a fresh install has to let its administrator in to
/// activate one. A file that exists and fails any check blocks sign-in with LICENSE_INVALID.
/// </summary>
public sealed class FileLicenseStatusReader(IConfiguration configuration, IClock clock) : ILicenseStatusReader
{
    public LicenseStatus Read()
    {
        var path = LicensePath();

        if (!File.Exists(path))
        {
            return LicenseStatus.Unlicensed();
        }

        try
        {
            return Verify(File.ReadAllText(path)).Status;
        }
        catch (Exception)
        {
            return Invalid("The license file could not be read.");
        }
    }

    public LicenseVerification Verify(string document)
    {
        try
        {
            using var envelope = JsonDocument.Parse(document);

            if (!envelope.RootElement.TryGetProperty("payload", out var payloadNode)
                || !envelope.RootElement.TryGetProperty("signature", out var signatureNode)
                || payloadNode.GetString() is not { Length: > 0 } encodedPayload
                || signatureNode.GetString() is not { Length: > 0 } encodedSignature)
            {
                return Refused("The license file is not a signed license.");
            }

            var payloadBytes = Convert.FromBase64String(encodedPayload);
            var signature = Convert.FromBase64String(encodedSignature);

            using var key = PublicKey();

            if (!key.VerifyData(
                    payloadBytes,
                    signature,
                    HashAlgorithmName.SHA256,
                    DSASignatureFormat.Rfc3279DerSequence))
            {
                return Refused("The license signature is not valid.", signature);
            }

            using var payload = JsonDocument.Parse(payloadBytes);
            var root = payload.RootElement;

            var licenseKey = root.TryGetProperty("key", out var keyNode) ? keyNode.GetString() : null;
            var tenant = root.TryGetProperty("tenant", out var tenantNode) ? tenantNode.GetString() : null;
            var seats = root.TryGetProperty("seats", out var seatsNode) && seatsNode.TryGetInt32(out var parsedSeats)
                ? parsedSeats
                : 0;
            var issued = ReadDate(root, "issuedOn");
            var expires = ReadDate(root, "expiresOn");

            if (string.IsNullOrWhiteSpace(licenseKey)
                || string.IsNullOrWhiteSpace(tenant)
                || seats < 1
                || issued is null
                || expires is null
                || expires < issued)
            {
                return Refused("The license payload is incomplete.", signature);
            }

            if (configuration["Tenant:Slug"] is { Length: > 0 } slug
                && !string.Equals(tenant, slug, StringComparison.Ordinal))
            {
                return Refused("The license was issued for another installation.", signature);
            }

            var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

            if (expires < today)
            {
                return new LicenseVerification(
                    new LicenseStatus(
                        LicenseState.Expired,
                        licenseKey,
                        seats,
                        issued,
                        expires,
                        tenant,
                        $"The license expired on {expires:yyyy-MM-dd}."),
                    signature);
            }

            if (issued > today)
            {
                return new LicenseVerification(
                    new LicenseStatus(
                        LicenseState.NotYetValid,
                        licenseKey,
                        seats,
                        issued,
                        expires,
                        tenant,
                        $"The license starts on {issued:yyyy-MM-dd}."),
                    signature);
            }

            return new LicenseVerification(
                new LicenseStatus(LicenseState.Valid, licenseKey, seats, issued, expires, tenant, null),
                signature);
        }
        catch (Exception)
        {
            // A malformed base64, a missing key, a truncated JSON: all of them are invalid and
            // none of them should surface a stack trace to the person at the login screen.
            return Refused("The license file could not be verified.");
        }
    }

    public string LicensePath() => configuration["License:Path"]
        ?? Path.Combine(AppContext.BaseDirectory, "license", "license.json");

    private ECDsa PublicKey()
    {
        var configured = configuration["License:PublicKey"];
        var bytes = Convert.FromBase64String(
            string.IsNullOrWhiteSpace(configured) ? LicenseKeys.PublicKey : configured);

        var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(bytes, out _);
        return key;
    }

    private static DateOnly? ReadDate(JsonElement payload, string name) =>
        payload.TryGetProperty(name, out var node)
        && DateOnly.TryParseExact(node.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static LicenseVerification Refused(string detail, byte[]? signature = null) =>
        new(new LicenseStatus(LicenseState.Invalid, null, null, null, null, null, detail), signature);

    private static LicenseStatus Invalid(string detail) =>
        new(LicenseState.Invalid, null, null, null, null, null, detail);
}
