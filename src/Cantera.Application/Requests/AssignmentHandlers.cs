using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Users;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Requests;

namespace Cantera.Application.Requests;

public sealed record AssignmentView(
    Guid Id,
    Guid RequestId,
    Guid RecruiterUserId,
    string RecruiterEmail,
    string RecruiterName,
    Guid AssignedBy,
    DateTimeOffset AssignedAt,
    string? Reason);

/// <summary>V2-007. The active assignment of a request and its history in the row.</summary>
public interface IAssignmentDirectory
{
    Task<AssignmentView> AssignAsync(
        Guid requestId,
        Guid recruiterUserId,
        Guid assignedBy,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<AssignmentView?> FindActiveAsync(Guid requestId, CancellationToken cancellationToken);
}

/// <summary>
/// V2-007. Only an approved request is assigned, and only to an active account holding the
/// Recruiter role. Reassignment closes the previous row and writes a new one, so the history keeps
/// who worked the request and why it moved.
/// </summary>
public sealed class AssignRequestHandler(
    IRequestDirectory requests,
    IUserDirectory users,
    IAssignmentDirectory assignments,
    IAuditContext audit,
    IClock clock)
{
    public async Task<AssignmentView> HandleAsync(
        Guid requestId,
        Guid recruiterUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(requestId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        if (request.Status != RequestStatus.Approved)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Only an approved request can be assigned.",
                field: "status");
        }

        var recruiter = await users.FindAsync(recruiterUserId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The recruiter does not exist.", field: "recruiterUserId");

        if (!recruiter.Account.Active || !recruiter.Roles.Contains(RoleKeys.Recruiter, StringComparer.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The recruiter must be an active account with the Recruiter role.",
                field: "recruiterUserId");
        }

        var actor = audit.ActorId
            ?? throw new InvalidOperationException("An assignment has an actor; the endpoint is not guarded.");

        return await assignments.AssignAsync(
            requestId, recruiterUserId, actor, reason, clock.UtcNow, cancellationToken);
    }
}

public sealed class ReadAssignmentHandler(IAssignmentDirectory assignments)
{
    public Task<AssignmentView?> HandleAsync(Guid requestId, CancellationToken cancellationToken) =>
        assignments.FindActiveAsync(requestId, cancellationToken);
}
