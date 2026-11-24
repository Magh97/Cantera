namespace Cantera.Domain.Iam;

/// <summary>
/// An operator of the system. Candidates never have an account (CAN-09), so every
/// row here is staff: requester, approver, recruiter, interviewer or administrator.
/// </summary>
public sealed class UserAccount
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? PasswordHash { get; set; }

    public string? ExternalSubject { get; set; }

    public byte[]? MfaSecretEncrypted { get; set; }

    public short FailedAttempts { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public bool MustChangePassword { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}
