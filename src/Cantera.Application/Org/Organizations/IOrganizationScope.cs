namespace Cantera.Application.Org.Organizations;

/// <summary>V2-002. What the membership list returns for one organization.</summary>
public sealed record OrganizationView(
    Guid Id,
    string Code,
    string Name,
    string Kind,
    Guid? ParentOrganizationId,
    bool Active);

/// <summary>
/// V2-002. The organization scope of the signed-in account. An administrator sees every
/// organization of the tenant; everybody else sees only the ones where they hold a membership.
/// The tenant boundary is already enforced by row-level security; this is the boundary inside it.
/// </summary>
public interface IOrganizationScope
{
    Task<IReadOnlyList<OrganizationView>> ListAsync(
        Guid userId,
        bool isAdministrator,
        CancellationToken cancellationToken);

    Task<bool> CanAccessAsync(
        Guid userId,
        Guid organizationId,
        bool isAdministrator,
        CancellationToken cancellationToken);
}
