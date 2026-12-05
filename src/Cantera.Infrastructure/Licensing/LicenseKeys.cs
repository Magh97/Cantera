namespace Cantera.Infrastructure.Licensing;

/// <summary>
/// ADR-0005. The vendor's public half, compiled into the binary so a copied licence cannot be
/// re-signed by editing a configuration file. The private half never ships; tests and the demo
/// override it with <c>License:PublicKey</c> and a key that exists only for that environment.
/// </summary>
public static class LicenseKeys
{
    /// <summary>SubjectPublicKeyInfo (DER) of the vendor's P-256 key, base64.</summary>
    public const string PublicKey =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAETca6tompZuk7twsTVTAgkeTPxaePDd7nt8puu+WVYs2Y2zVZkUia8s5H+W4NLGQqfyQIHxL5cPfTofReo0JlSw==";
}
