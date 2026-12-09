namespace Cantera.Application.Requests;

/// <summary>V2-043. One active fixed approver as the chain reads it.</summary>
public sealed record RequestApproverRow(
    Guid Id,
    Guid? OrganizationId,
    Guid? UnitId,
    short Level,
    Guid UserId,
    string Email,
    string FullName);

/// <summary>
/// V2-043. The fixed approvers that can serve one request: its unit, its organization and the tenant
/// default. The resolver picks the most specific scope that has rows; the CRUD of V2-045 writes them.
/// </summary>
public interface IRequestApproverDirectory
{
    Task<IReadOnlyList<RequestApproverRow>> ListActiveAsync(
        Guid unitId,
        Guid? organizationId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Every active fixed approver of the tenant, with its scope. The list resolves the chain
    /// for a page in one read instead of one read per pending request (NFR-1.1).
    /// </summary>
    Task<IReadOnlyList<RequestApproverRow>> ListActiveAllAsync(CancellationToken cancellationToken);
}
