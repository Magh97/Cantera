namespace Cantera.Domain.Iam;

/// <summary>
/// V2-005. A pending invitation: the email, the organization, the role and the unit it grants,
/// and a hashed one-time token. The account can exist without a password until the invitation is
/// accepted; that is what makes the link the credential.
/// </summary>
public sealed class UserInvitation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid OrganizationId { get; set; }

    public Guid RoleId { get; set; }

    public Guid? UnitId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? AcceptedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
