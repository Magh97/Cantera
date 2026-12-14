using System.Globalization;
using System.Text.RegularExpressions;
using Cantera.Domain.Common;

namespace Cantera.Domain.Candidates;

/// <summary>
/// V2-011. The candidate's personal record, one row per candidate. The identifying numbers do not
/// live here in clear: the row keeps a hash for the portal check and a ciphertext that only the
/// authorized use case opens. Validation runs before the write, so a malformed CURP or an underage
/// birth date never reaches the database.
/// </summary>
public sealed partial class CandidateProfile
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    /// <summary>SHA-256 of the normalized CURP; the portal compares against this.</summary>
    public string CurpHash { get; set; } = string.Empty;

    /// <summary>AES-GCM payload, base64. The clear value never reaches this column.</summary>
    public string CurpCiphertext { get; set; } = string.Empty;

    public string NssCiphertext { get; set; } = string.Empty;

    public DateOnly BirthDate { get; set; }

    /// <summary>V2-016. The current photo; the previous file stays in `stored_file` without a link.</summary>
    public Guid? PhotoFileId { get; set; }

    public string Street { get; set; } = string.Empty;

    public string ExteriorNumber { get; set; } = string.Empty;

    public string? InteriorNumber { get; set; }

    public string Neighborhood { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public string PostalCode { get; set; } = string.Empty;

    public string EmergencyName { get; set; } = string.Empty;

    public string EmergencyRelationship { get; set; } = string.Empty;

    public string EmergencyPhone { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>V2-011. Creates the profile from already-validated data and the protected values.</summary>
    public static CandidateProfile Create(
        Guid tenantId,
        Guid candidateId,
        CandidateProfileData data,
        string curpHash,
        string curpCiphertext,
        string nssCiphertext,
        DateTimeOffset now)
    {
        var profile = new CandidateProfile
        {
            TenantId = tenantId,
            CandidateId = candidateId,
            CreatedAt = now,
        };

        profile.Apply(data, curpHash, curpCiphertext, nssCiphertext, now, DateOnly.FromDateTime(now.UtcDateTime));
        return profile;
    }

    /// <summary>V2-011. Replaces the personal data, the hash and both ciphertexts in one call.</summary>
    public void Update(
        CandidateProfileData data,
        string curpHash,
        string curpCiphertext,
        string nssCiphertext,
        DateTimeOffset now)
    {
        Apply(data, curpHash, curpCiphertext, nssCiphertext, now, DateOnly.FromDateTime(now.UtcDateTime));
    }

    /// <summary>V2-016. Points the profile at the new photo without touching the personal data.</summary>
    public void SetPhoto(Guid fileId, DateTimeOffset now)
    {
        PhotoFileId = fileId;
        UpdatedAt = now;
    }

    /// <summary>S-05. Rewrites the deterministic hash after a legacy row or key rotation matched.</summary>
    public void SetCurpHash(string curpHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(curpHash))
        {
            throw new InvalidOperationException("A profile hash cannot be empty.");
        }

        CurpHash = curpHash;
        UpdatedAt = now;
    }

    private void Apply(
        CandidateProfileData data,
        string curpHash,
        string curpCiphertext,
        string nssCiphertext,
        DateTimeOffset now,
        DateOnly today)
    {
        var curp = NormalizeCurp(data.Curp);
        var nss = NormalizeNss(data.Nss);

        ValidateCurp(curp, data.BirthDate);
        ValidateBirthDate(data.BirthDate, today);
        ValidateNss(nss);
        ValidateAddress(data);
        ValidateEmergency(data);
        ValidateProtected(curpHash, curpCiphertext, nssCiphertext);

        CurpHash = curpHash;
        CurpCiphertext = curpCiphertext;
        NssCiphertext = nssCiphertext;
        BirthDate = data.BirthDate;
        Street = Required(data.Street, "street", 160);
        ExteriorNumber = Required(data.ExteriorNumber, "exteriorNumber", 20);
        InteriorNumber = Optional(data.InteriorNumber, "interiorNumber", 20);
        Neighborhood = Required(data.Neighborhood, "neighborhood", 120);
        City = Required(data.City, "city", 120);
        State = Required(data.State, "state", 80);
        PostalCode = Required(data.PostalCode, "postalCode", 5);
        EmergencyName = Required(data.EmergencyName, "emergencyName", 160);
        EmergencyRelationship = Required(data.EmergencyRelationship, "emergencyRelationship", 60);
        EmergencyPhone = Required(data.EmergencyPhone, "emergencyPhone", 30);
        UpdatedAt = now;
    }

    private static void ValidateCurp(string curp, DateOnly birthDate)
    {
        if (!CurpPattern().IsMatch(curp))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The CURP has the eighteen-character structure the registry uses.",
                field: "curp");
        }

        var encoded = curp.Substring(4, 6);

        if (!string.Equals(encoded, birthDate.ToString("yyMMdd", CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The birth date does not match the date inside the CURP.",
                field: "birthDate");
        }
    }

    private static void ValidateBirthDate(DateOnly birthDate, DateOnly today)
    {
        if (birthDate > today)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The birth date cannot be in the future.",
                field: "birthDate");
        }

        var age = today.Year - birthDate.Year;

        if (birthDate > today.AddYears(-age))
        {
            age--;
        }

        if (age < 18)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The candidate must be at least 18 years old.",
                field: "birthDate");
        }

        if (age > 100)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The birth date is older than the record accepts.",
                field: "birthDate");
        }
    }

    private static void ValidateNss(string nss)
    {
        if (!NssPattern().IsMatch(nss))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The NSS is eleven digits.",
                field: "nss");
        }
    }

    private static void ValidateAddress(CandidateProfileData data)
    {
        if (!PostalCodePattern().IsMatch((data.PostalCode ?? string.Empty).Trim()))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The postal code is five digits.",
                field: "postalCode");
        }
    }

    private static void ValidateEmergency(CandidateProfileData data)
    {
        var phone = (data.EmergencyPhone ?? string.Empty).Trim();

        if (!PhonePattern().IsMatch(phone))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The emergency phone has between seven and twenty digits, spaces or symbols.",
                field: "emergencyPhone");
        }
    }

    private static void ValidateProtected(string hash, string curpCiphertext, string nssCiphertext)
    {
        if (string.IsNullOrWhiteSpace(hash)
            || string.IsNullOrWhiteSpace(curpCiphertext)
            || string.IsNullOrWhiteSpace(nssCiphertext))
        {
            throw new InvalidOperationException("A profile is stored with its hash and both ciphertexts.");
        }
    }

    public static bool IsCurpFormat(string? value) =>
        CurpPattern().IsMatch((value ?? string.Empty).Trim().ToUpperInvariant());

    private static string NormalizeCurp(string? value) =>
        (value ?? string.Empty).Trim().ToUpperInvariant();

    private static string NormalizeNss(string? value) =>
        (value ?? string.Empty).Trim();

    private static string Required(string? value, string field, int maxLength)
    {
        var trimmed = (value ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The field is required.", field: field);
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The field is at most {maxLength} characters.",
                field: field);
        }

        return trimmed;
    }

    private static string? Optional(string? value, string field, int maxLength)
    {
        var trimmed = (value ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The field is at most {maxLength} characters.",
                field: field);
        }

        return trimmed;
    }

    [GeneratedRegex("^[A-Z][AEIOUX][A-Z]{2}\\d{6}[HM](AS|BC|BS|CC|CL|CM|CS|CH|DF|DG|GT|GR|HG|JC|MC|MN|MS|NT|NL|OC|PL|QT|QR|SP|SL|SR|TC|TS|TL|VZ|YN|ZS|NE)[B-DF-HJ-NP-TV-Z]{3}[A-Z0-9]\\d$")]
    private static partial Regex CurpPattern();

    [GeneratedRegex("^\\d{11}$")]
    private static partial Regex NssPattern();

    [GeneratedRegex("^\\d{5}$")]
    private static partial Regex PostalCodePattern();

    [GeneratedRegex("^[0-9+() .-]{7,20}$")]
    private static partial Regex PhonePattern();
}

/// <summary>V2-011. The raw personal data a save carries; the checkout and the audit never keep it.</summary>
public sealed record CandidateProfileData(
    string Curp,
    string Nss,
    DateOnly BirthDate,
    string Street,
    string ExteriorNumber,
    string? InteriorNumber,
    string Neighborhood,
    string City,
    string State,
    string PostalCode,
    string EmergencyName,
    string EmergencyRelationship,
    string EmergencyPhone);
