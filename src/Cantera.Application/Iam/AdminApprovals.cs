using Cantera.Application.Candidates;
using Cantera.Application.Iam.Users;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Application.Iam;

/// <summary>
/// G3. A destructive action is requested here and can only be executed by a different
/// administrator. The queue is per tenant; the request, the decision and the action all leave an
/// audit trail.
/// </summary>
public sealed record AdminApprovalView(
    Guid Id,
    string Action,
    Guid TargetId,
    string TargetLabel,
    string? Reason,
    Guid RequestedBy,
    string? RequestedByEmail,
    DateTimeOffset RequestedAt,
    string Status,
    Guid? DecidedBy,
    string? DecidedByEmail,
    DateTimeOffset? DecidedAt,
    string? DecisionReason);

public interface IAdminApprovalDirectory
{
    Task<AdminApprovalView?> FindPendingAsync(string action, Guid targetId, CancellationToken cancellationToken);

    Task<AdminApprovalView> AddAsync(
        string action, Guid targetId, string? reason, Guid requestedBy, CancellationToken cancellationToken);

    Task<AdminApprovalView?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminApprovalView>> ListAsync(string? status, CancellationToken cancellationToken);

    /// <summary>Atomically moves a pending request to approved for a different administrator.</summary>
    Task<AdminApprovalView> ClaimAsync(Guid id, Guid actorId, CancellationToken cancellationToken);

    /// <summary>Returns an approved claim to pending when the action it authorised failed.</summary>
    Task ReleaseAsync(Guid id, Guid actorId, CancellationToken cancellationToken);

    Task<AdminApprovalView> RejectAsync(Guid id, Guid actorId, string reason, CancellationToken cancellationToken);
}

public sealed class AdminApprovalHandlers(
    IAdminApprovalDirectory approvals,
    ICandidateDirectory candidates,
    UserAdministrationHandlers users,
    EraseCandidateHandler erasures)
{
    private const int MaximumReason = 500;

    public async Task<AdminApprovalView> RequestUserDeactivationAsync(
        Guid targetId, string? reason, Guid requestedBy, CancellationToken cancellationToken)
    {
        var existing = await approvals.FindPendingAsync(AdminActions.UserDeactivate, targetId, cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var target = await users.GetAsync(targetId, cancellationToken);

        if (target.Id == requestedBy)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "An account cannot deactivate itself.",
                field: "active");
        }

        if (!target.Active)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The account is already inactive.",
                field: "active");
        }

        return await approvals.AddAsync(
            AdminActions.UserDeactivate, targetId, CleanReason(reason), requestedBy, cancellationToken);
    }

    public async Task<AdminApprovalView> RequestCandidateEraseAsync(
        Guid targetId, string? reason, Guid requestedBy, CancellationToken cancellationToken)
    {
        var existing = await approvals.FindPendingAsync(AdminActions.CandidateErase, targetId, cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var target = await candidates.GetAsync(targetId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.");

        if (target.AnonymizedAt is not null)
        {
            throw new DomainException(ErrorCodes.Conflict, "The candidate is already anonymized.");
        }

        return await approvals.AddAsync(
            AdminActions.CandidateErase, targetId, CleanReason(reason), requestedBy, cancellationToken);
    }

    public Task<IReadOnlyList<AdminApprovalView>> ListAsync(string? status, CancellationToken cancellationToken)
    {
        var filter = string.IsNullOrWhiteSpace(status) ? AdminApprovalStatus.Pending : status.Trim().ToLowerInvariant();

        if (!AdminApprovalStatus.IsKnown(filter))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status filter is pending, approved or rejected.",
                field: "status");
        }

        return approvals.ListAsync(filter, cancellationToken);
    }

    public async Task<AdminApprovalView> DecideAsync(
        Guid id, Guid actorId, bool approve, string? reason, CancellationToken cancellationToken)
    {
        if (!approve)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "A rejection needs its reason.",
                    field: "reason");
            }

            return await approvals.RejectAsync(id, actorId, CleanReason(reason)!, cancellationToken);
        }

        // The claim is a conditional UPDATE: only one concurrent decision can move the row out of
        // pending, and the requester can never be the one who claims it.
        var approval = await approvals.ClaimAsync(id, actorId, cancellationToken);

        try
        {
            switch (approval.Action)
            {
                case AdminActions.UserDeactivate:
                    await users.UpdateAsync(
                        approval.TargetId,
                        actorId,
                        new Patch<string>(default!, isSet: false),
                        new Patch<string>(default!, isSet: false),
                        new Patch<bool>(false, isSet: true),
                        cancellationToken);
                    break;

                case AdminActions.CandidateErase:
                    await erasures.HandleAsync(approval.TargetId, cancellationToken);
                    break;

                default:
                    throw new DomainException(
                        ErrorCodes.Conflict,
                        "The approval names an action this installation cannot execute.");
            }
        }
        catch
        {
            await approvals.ReleaseAsync(id, actorId, CancellationToken.None);
            throw;
        }

        return approval;
    }

    private static string? CleanReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        var text = reason.Trim();

        if (text.Length > MaximumReason)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The reason cannot exceed {MaximumReason} characters.",
                field: "reason");
        }

        return text;
    }
}
