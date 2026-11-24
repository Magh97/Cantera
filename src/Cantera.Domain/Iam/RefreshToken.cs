namespace Cantera.Domain.Iam;

/// <summary>
/// A rotated refresh token. Rotation and reuse detection arrive with T-006; the
/// table exists from the first migration so the family is never retrofitted.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public Guid FamilyId { get; set; }

    public DateTimeOffset IssuedAt { get; private set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RotatedAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
}
