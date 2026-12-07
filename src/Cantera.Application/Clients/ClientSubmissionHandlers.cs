using Cantera.Domain.Common;
using Cantera.Domain.Clients;

namespace Cantera.Application.Clients;

/// <summary>V2-111. One submission with the client it was sent to.</summary>
public sealed record ClientSubmissionView(
    Guid Id,
    Guid ApplicationId,
    Guid CandidateId,
    string CandidateName,
    string VacancyTitle,
    Guid OrganizationId,
    string OrganizationName,
    string Status,
    string? Reason,
    DateTimeOffset SentAt,
    DateTimeOffset? RespondedAt);

public interface IClientSubmissionDirectory
{
    Task<IReadOnlyList<ClientSubmissionView>> ListForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClientSubmissionView>> ListForOrganizationAsync(
        Guid organizationId, CancellationToken cancellationToken);

    Task<ClientSubmissionView> SendAsync(
        Guid applicationId, Guid organizationId, Guid actorId, CancellationToken cancellationToken);

    Task<ClientSubmissionView> AcceptAsync(Guid id, Guid actorId, CancellationToken cancellationToken);

    Task<ClientSubmissionView> RejectAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken);

    Task<ClientSubmissionView> WithdrawAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>
/// V2-111. The agency sends and withdraws; the client accepts or rejects with a reason. The client
/// of the submission is the only one that answers it.
/// </summary>
public sealed class ClientSubmissionHandlers(IClientSubmissionDirectory submissions)
{
    public Task<IReadOnlyList<ClientSubmissionView>> ListForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken) =>
        submissions.ListForApplicationAsync(applicationId, cancellationToken);

    public Task<IReadOnlyList<ClientSubmissionView>> ListForOrganizationAsync(
        Guid organizationId, CancellationToken cancellationToken) =>
        submissions.ListForOrganizationAsync(organizationId, cancellationToken);

    public Task<ClientSubmissionView> SendAsync(
        Guid applicationId, Guid organizationId, Guid actorId, CancellationToken cancellationToken) =>
        submissions.SendAsync(applicationId, organizationId, actorId, cancellationToken);

    public Task<ClientSubmissionView> AcceptAsync(
        Guid id, Guid actorId, CancellationToken cancellationToken) =>
        submissions.AcceptAsync(id, actorId, cancellationToken);

    public Task<ClientSubmissionView> RejectAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        if ((reason ?? string.Empty).Trim().Length < ClientSubmission.MinimumReasonLength)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                $"A rejection needs a reason of at least {ClientSubmission.MinimumReasonLength} characters.",
                "reason");
        }

        return submissions.RejectAsync(id, reason, actorId, cancellationToken);
    }

    public Task<ClientSubmissionView> WithdrawAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken) =>
        submissions.WithdrawAsync(id, reason, actorId, cancellationToken);
}
