namespace Cantera.Application.Abstractions;

/// <summary>
/// The account behind a request, with its roles read now rather than at issue time:
/// IAM-04 says removing a role takes effect on the next request, and a token minted an
/// hour ago would still carry the old set.
/// </summary>
public sealed record SessionUser(
    Guid Id,
    Guid TenantId,
    string Email,
    string FullName,
    bool Active,
    bool MfaEnabled,
    bool MustChangePassword,
    IReadOnlySet<string> Roles);

public interface IIdentityDirectory
{
    /// <summary>Returns null when the account does not exist in that tenant.</summary>
    Task<SessionUser?> FindSessionUserAsync(
        Guid userId, Guid tenantId, CancellationToken cancellationToken, Guid? familyId = null);

    /// <summary>The roles the tenant has, seeded with the five fixed ones (IAM-03).</summary>
    Task<IReadOnlyList<TenantRole>> ListRolesAsync(Guid tenantId, CancellationToken cancellationToken);
}

public sealed record TenantRole(Guid Id, string Key, string Name, bool Fixed);
