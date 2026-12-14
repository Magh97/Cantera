using Cantera.Domain.Common;

namespace Cantera.Domain.Iam;

/// <summary>
/// IAM-06. An account is created with an email and a name, and a password that is either set
/// by the administrator or issued as a temporary credential the user must replace. Deactivation
/// is a flag, never a delete: the person's authorship of past approvals has to survive them.
/// </summary>
public sealed partial class UserAccount
{
    public const int MinimumPasswordLength = 12;

    // S-08. A bound keeps a huge payload from reaching the Argon2 hasher.
    public const int MaximumPasswordLength = 128;

    public void Register(string email, string fullName)
    {
        UpdateProfile(fullName, email);
    }

    public void UpdateProfile(string fullName, string email)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The full name is required.", field: "fullName");
        }

        Email = NormalizeEmail(email);
        FullName = fullName.Trim();
    }

    public void SetPassword(string passwordHash, bool mustChange)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The password hash is required.", field: "password");
        }

        PasswordHash = passwordHash;
        MustChangePassword = mustChange;
        FailedAttempts = 0;
        LockedUntil = null;
    }

    public void Deactivate()
    {
        Active = false;
    }

    public void Activate()
    {
        Active = true;
    }

    private static string NormalizeEmail(string email)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        var at = normalized.IndexOf('@', StringComparison.Ordinal);

        if (at <= 0 || at == normalized.Length - 1 || normalized.Contains(' ', StringComparison.Ordinal) || normalized.Count(c => c == '@') != 1)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The email is not a valid address.", field: "email");
        }

        return normalized;
    }
}
