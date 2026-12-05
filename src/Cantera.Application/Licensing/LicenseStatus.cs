using Cantera.Domain.Common;

namespace Cantera.Application.Licensing;

/// <summary>
/// TEN-05. The four states a licence file can put an installation in. Unlicensed is not invalid:
/// a fresh install has no file yet, and sign-in stays open so an administrator can activate one.
/// </summary>
public enum LicenseState
{
    Unlicensed,
    Valid,
    Invalid,
    Expired,
    NotYetValid,
}

/// <summary>
/// TEN-05 and ADR-0005. What the file on disk says. Sign-in asks one question of it —
/// <see cref="BlocksSignIn"/> — and the screen shows the rest for support.
/// </summary>
public sealed record LicenseStatus(
    LicenseState State,
    string? Key,
    int? Seats,
    DateOnly? IssuedOn,
    DateOnly? ExpiresOn,
    string? Tenant,
    string? Detail)
{
    public static LicenseStatus Unlicensed() => new(
        LicenseState.Unlicensed,
        null,
        null,
        null,
        null,
        null,
        "No license file is present; the installation serves unlicensed until one is activated.");

    public bool BlocksSignIn => State is LicenseState.Invalid or LicenseState.Expired or LicenseState.NotYetValid;

    /// <summary>The error code sign-in answers with; null while the installation may serve.</summary>
    public string? Code => BlocksSignIn ? ErrorCodes.LicenseInvalid : null;
}

/// <summary>
/// The verification of one document, before it is written. The signature travels back so the
/// activation can store exactly what it verified instead of parsing the file a second time.
/// </summary>
public sealed record LicenseVerification(LicenseStatus Status, byte[]? Signature);

/// <summary>The licence as the API returns it: schema words, exact dates and the refusal code.</summary>
public sealed record LicenseView(
    string State,
    string? Key,
    bool BlocksSignIn,
    int? Seats,
    DateOnly? IssuedOn,
    DateOnly? ExpiresOn,
    string? Tenant,
    string? Code,
    string? Detail)
{
    public static LicenseView From(LicenseStatus status) => new(
        Word(status.State),
        status.Key,
        status.BlocksSignIn,
        status.Seats,
        status.IssuedOn,
        status.ExpiresOn,
        status.Tenant,
        status.Code,
        status.Detail);

    public static string Word(LicenseState state) => state switch
    {
        LicenseState.Valid => "valid",
        LicenseState.Invalid => "invalid",
        LicenseState.Expired => "expired",
        LicenseState.NotYetValid => "not_yet_valid",
        _ => "unlicensed",
    };
}

/// <summary>
/// ADR-0005. The only door to the licence: a local file, verified with the vendor's public key.
/// Nothing here opens a connection, and that is a design constraint, not an omission.
/// </summary>
public interface ILicenseStatusReader
{
    LicenseStatus Read();

    /// <summary>Verifies a document without storing it; activation writes only what passes.</summary>
    LicenseVerification Verify(string document);
}
