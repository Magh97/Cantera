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
        var path = configuration["License:Path"]
            ?? Path.Combine(AppContext.BaseDirectory, "license", "license.json");

        if (!File.Exists(path))
        {
            return LicenseStatus.Unlicensed();
        }

        try
        {
            using var envelope = JsonDocument.Parse(File.ReadAllText(path));

            if (!envelope.RootElement.TryGetProperty("payload", out var payloadNode)
                || !envelope.RootElement.TryGetProperty("signature", out var signatureNode)
                || payloadNode.GetString() is not { Length: > 0 } encodedPayload
                || signatureNode.GetString() is not { Length: > 0 } encodedSignature)
            {
                return Invalid("The license file is not a signed license.");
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
                return Invalid("The license signature is not valid.");
            }

            using var payload = JsonDocument.Parse(payloadBytes);
            var root = payload.RootElement;

            var tenant = root.TryGetProperty("tenant", out var tenantNode) ? tenantNode.GetString() : null;
            var seats = root.TryGetProperty("seats", out var seatsNode) && seatsNode.TryGetInt32(out var parsedSeats)
                ? parsedSeats
                : 0;
            var issued = ReadDate(root, "issuedOn");
            var expires = ReadDate(root, "expiresOn");

            if (string.IsNullOrWhiteSpace(tenant) || seats < 1 || issued is null || expires is null || expires < issued)
            {
                return Invalid("The license payload is incomplete.");
            }

            if (configuration["Tenant:Slug"] is { Length: > 0 } slug
                && !string.Equals(tenant, slug, StringComparison.Ordinal))
            {
                return Invalid("The license was issued for another installation.");
            }

            var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

            if (expires < today)
            {
                return new LicenseStatus(
                    LicenseState.Expired,
                    seats,
                    issued,
                    expires,
                    tenant,
                    $"The license expired on {expires:yyyy-MM-dd}.");
            }

            if (issued > today)
            {
                return new LicenseStatus(
                    LicenseState.NotYetValid,
                    seats,
                    issued,
                    expires,
                    tenant,
                    $"The license starts on {issued:yyyy-MM-dd}.");
            }

            return new LicenseStatus(LicenseState.Valid, seats, issued, expires, tenant, null);
        }
        catch (Exception)
        {
            // A malformed base64, a missing key, a truncated JSON: all of them are invalid and
            // none of them should surface a stack trace to the person at the login screen.
            return Invalid("The license file could not be verified.");
        }
    }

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

    private static LicenseStatus Invalid(string detail) =>
        new(LicenseState.Invalid, null, null, null, null, detail);
}
