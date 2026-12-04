using Cantera.Domain.Common;

namespace Cantera.Domain.Candidates;

/// <summary>
/// CAN-02. A person, not an account: candidates live outside the authentication system by design
/// (CAN-09), and this record is the only place the product keeps their contact data.
///
/// The email is the identity among living records — two candidates with one address are one person
/// the recruiter cannot tell apart, and a merge needs exactly one row to keep. Anonymizing rewrites
/// it, which is what frees the address the day the person asks to be forgotten.
/// </summary>
public sealed partial class Candidate
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public Guid? SourceChannelId { get; set; }

    public bool Blocked { get; set; }

    public DateTimeOffset? AnonymizedAt { get; private set; }

    public DateTimeOffset LastActivityAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }
}

public sealed partial class Candidate
{
    /// <summary>
    /// The address that replaces a real one. Derived from the identifier so it stays unique per
    /// tenant and cannot be mistaken for a mailbox somebody reads.
    /// </summary>
    public string AnonymousEmail => $"anonimizado-{Id:N}@invalid";

    public void Register(string fullName, string email, string? phone)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The candidate needs a name.", field: "fullName");
        }

        FullName = fullName.Trim();
        Email = NormalizeEmail(email);
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    }

    /// <summary>
    /// The identifying fields are rewritten and the record is stamped. The applications and the
    /// timeline stay: CAN-05 asks for the history with an anonymous actor, not for a hole where a
    /// person used to be.
    /// </summary>
    public void Anonymize(DateTimeOffset at)
    {
        if (AnonymizedAt is not null)
        {
            return;
        }

        FullName = "Candidato anonimizado";
        Email = AnonymousEmail;
        Phone = null;
        AnonymizedAt = at;
    }

    private static string NormalizeEmail(string? email)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        var at = normalized.IndexOf('@', StringComparison.Ordinal);

        if (at <= 0 || at == normalized.Length - 1 || normalized.Contains(' ', StringComparison.Ordinal) ||
            normalized.Count(character => character == '@') != 1)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The candidate email is not a valid address.", field: "email");
        }

        return normalized;
    }
}
