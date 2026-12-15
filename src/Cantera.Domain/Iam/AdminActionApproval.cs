using Cantera.Domain.Common;

namespace Cantera.Domain.Iam;

/// <summary>
/// G3. A destructive administrator action waits for a second administrator. The request records
/// who asked, what is being touched and why; the decision is a different account and is audited
/// with the action it authorises.
/// </summary>
public static class AdminActions
{
    public const string UserDeactivate = "user.deactivate";
    public const string CandidateErase = "candidate.erase";

    public static bool IsKnown(string? action) =>
        action is UserDeactivate or CandidateErase;
}

public static class AdminApprovalStatus
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";

    public static bool IsKnown(string? status) =>
        status is Pending or Approved or Rejected;
}

public sealed class AdminActionApproval
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Action { get; private set; } = string.Empty;

    public Guid TargetId { get; private set; }

    public string? Reason { get; private set; }

    public Guid RequestedBy { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public string Status { get; private set; } = AdminApprovalStatus.Pending;

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? DecisionReason { get; private set; }

    public static AdminActionApproval Request(
        Guid tenantId,
        string action,
        Guid targetId,
        string? reason,
        Guid requestedBy,
        DateTimeOffset now)
    {
        if (!AdminActions.IsKnown(action))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The destructive action is not one this queue knows.",
                field: "action");
        }

        if (tenantId == Guid.Empty || targetId == Guid.Empty || requestedBy == Guid.Empty)
        {
            throw new InvalidOperationException("An approval needs its tenant, its target and its requester.");
        }

        return new AdminActionApproval
        {
            TenantId = tenantId,
            Action = action,
            TargetId = targetId,
            Reason = Clean(reason),
            RequestedBy = requestedBy,
            RequestedAt = now,
        };
    }

    public void Approve(Guid actorId, DateTimeOffset now)
    {
        EnsureCanDecide(actorId);

        Status = AdminApprovalStatus.Approved;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = null;
    }

    public void Reject(Guid actorId, string? reason, DateTimeOffset now)
    {
        EnsureCanDecide(actorId);

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A rejection needs its reason.",
                field: "reason");
        }

        Status = AdminApprovalStatus.Rejected;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = reason.Trim();
    }

    private void EnsureCanDecide(Guid actorId)
    {
        if (Status != AdminApprovalStatus.Pending)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "This approval has already been decided.");
        }

        if (actorId == RequestedBy)
        {
            throw new DomainException(
                ErrorCodes.SecondAdministratorRequired,
                "A second administrator has to decide this request.",
                field: "approver");
        }
    }

    private static string? Clean(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
}
