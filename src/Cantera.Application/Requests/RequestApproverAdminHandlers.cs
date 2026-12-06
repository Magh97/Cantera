namespace Cantera.Application.Requests;

/// <summary>V2-045. One fixed approver as the catalogue reads it, with the scope and the account names.</summary>
public sealed record RequestApproverView(
    Guid Id,
    Guid? OrganizationId,
    string? OrganizationName,
    Guid? UnitId,
    string? UnitName,
    short Level,
    Guid UserId,
    string UserEmail,
    string UserFullName,
    bool Active,
    DateTimeOffset CreatedAt);

/// <summary>V2-045. What the catalogue sends; the scope is the unit, the organization or the tenant.</summary>
public sealed record RequestApproverCommand(
    Guid? OrganizationId,
    Guid? UnitId,
    short? Level,
    Guid? UserId,
    bool? Active);

/// <summary>V2-046. One account that can be a fixed approver: active and holds the Aprobador role.</summary>
public sealed record ApproverAccountRow(Guid Id, string Email, string FullName);

/// <summary>V2-045 and V2-046. The catalogue of fixed approvers, read and written by the Gerente de RH and the
/// administrator. A scope is zero or one of unit and organization; the account must be active and
/// hold the Aprobador role; a level repeats only across scopes.
/// </summary>
public interface IRequestApproverAdminDirectory
{
    Task<IReadOnlyList<RequestApproverView>> ListAsync(
        Guid? unitId,
        Guid? organizationId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApproverAccountRow>> ListAccountsAsync(CancellationToken cancellationToken);

    Task<RequestApproverView> CreateAsync(
        RequestApproverCommand command,
        CancellationToken cancellationToken);

    Task<RequestApproverView> UpdateAsync(
        Guid id,
        RequestApproverCommand command,
        CancellationToken cancellationToken);

    Task<RequestApproverView> DeactivateAsync(
        Guid id,
        CancellationToken cancellationToken);
}

public sealed class ListRequestApproversHandler(IRequestApproverAdminDirectory directory)
{
    public Task<IReadOnlyList<RequestApproverView>> HandleAsync(
        Guid? unitId,
        Guid? organizationId,
        CancellationToken cancellationToken) =>
        directory.ListAsync(unitId, organizationId, cancellationToken);
}

public sealed class ListApproverAccountsHandler(IRequestApproverAdminDirectory directory)
{
    public Task<IReadOnlyList<ApproverAccountRow>> HandleAsync(CancellationToken cancellationToken) =>
        directory.ListAccountsAsync(cancellationToken);
}

public sealed class CreateRequestApproverHandler(IRequestApproverAdminDirectory directory)
{
    public Task<RequestApproverView> HandleAsync(
        RequestApproverCommand command,
        CancellationToken cancellationToken) =>
        directory.CreateAsync(command, cancellationToken);
}

public sealed class UpdateRequestApproverHandler(IRequestApproverAdminDirectory directory)
{
    public Task<RequestApproverView> HandleAsync(
        Guid id,
        RequestApproverCommand command,
        CancellationToken cancellationToken) =>
        directory.UpdateAsync(id, command, cancellationToken);
}

public sealed class DeactivateRequestApproverHandler(IRequestApproverAdminDirectory directory)
{
    public Task<RequestApproverView> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        directory.DeactivateAsync(id, cancellationToken);
}
