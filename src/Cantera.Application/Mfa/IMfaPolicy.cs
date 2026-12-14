using Cantera.Domain.Iam;

namespace Cantera.Application.Mfa;

/// <summary>IAM-09. Whether the installation refuses an administrator without a second factor.</summary>
public interface IMfaPolicy
{
    bool RequiredForAdministrators { get; }
}

/// <summary>RFC 6238. TOTP with SHA-1, six digits and a thirty-second step.</summary>
public interface ITotp
{
    string CreateSecret();

    bool Verify(string secret, string? code, DateTimeOffset now);

    /// <summary>S-07. Returns the time step the code matched (or null), so a code is never accepted twice.</summary>
    long? VerifyStep(string secret, string? code, DateTimeOffset now);

    string OtpauthUri(string issuer, string account, string secret);
}

public static class MfaScopes
{
    public const string Enrollment = "mfa_enroll";

    public const string Challenge = "mfa_challenge";
}

/// <summary>What the enrollment screen needs to draw the QR and start the authenticator.</summary>
public sealed record MfaEnrollmentView(string Secret, string OtpauthUri);

/// <summary>Confirmation answers with the one fact the client needs.</summary>
public sealed record MfaConfirmationView(bool Enabled);
