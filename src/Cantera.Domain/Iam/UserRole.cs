namespace Cantera.Domain.Iam;

/// <summary>
/// The join between a user and a role. Part of the composite key, so the same user
/// cannot hold the same role twice and a role cannot cross a tenant boundary.
/// </summary>
public sealed class UserRole
{
    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    public Guid RoleId { get; set; }
}
