using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Users;
using Cantera.Domain.Iam;

namespace Cantera.Application.Requests;

/// <summary>
/// Who gets told. A submission asks the first level; a first approval asks the second; a rejection
/// or a final approval returns to the requester. A level backed by a role is several people, so the
/// outbox gets one row per address — "dirección" is not a mailbox.
/// </summary>
public static class RequestNotices
{
    public const string Submitted = "request.submitted";

    public const string Approved = "request.approved";

    public const string Rejected = "request.rejected";

    public static async Task<IReadOnlyList<RequestNotification>> ForLevelAsync(
        Guid requestId,
        ExpectedApprover expected,
        string templateKey,
        IUserDirectory users,
        CancellationToken cancellationToken)
    {
        if (expected.Email is { } email)
        {
            return [new RequestNotification(templateKey, email, requestId)];
        }

        var role = expected.Basis == "direction" ? RoleKeys.Direction : RoleKeys.Approver;
        var emails = await users.EmailsInRoleAsync(role, cancellationToken);

        return emails.Select(candidate => new RequestNotification(templateKey, candidate, requestId)).ToList();
    }

    public static async Task<IReadOnlyList<RequestNotification>> ForRequesterAsync(
        Guid requestId,
        Guid requesterId,
        string templateKey,
        IUserDirectory users,
        CancellationToken cancellationToken)
    {
        var requester = await users.FindAsync(requesterId, cancellationToken);

        return requester is null
            ? []
            : [new RequestNotification(templateKey, requester.Account.Email, requestId)];
    }
}
