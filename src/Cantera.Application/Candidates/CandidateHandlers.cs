using Cantera.Application.Abstractions;
using Cantera.Domain.Common;

namespace Cantera.Application.Candidates;

/// <summary>The candidate as the creation call answers, with the application it opened.</summary>
public sealed record CandidateView(
    Guid Id,
    string FullName,
    string Email,
    string? Phone,
    Guid? SourceChannelId,
    Guid ApplicationId,
    Guid VacancyId,
    Guid StageId,
    string StageName);

/// <summary>Everything the directory needs to write one candidate and its first application.</summary>
public sealed record CreateCandidateCommand(
    Guid IntakeId,
    string? FullName,
    string? Email,
    string? Phone,
    string NoticeVersion);

/// <summary>
/// CAN-01, CAN-02 and CAN-04. Writes the candidate, the consent, the first application and the
/// timeline event in one transaction, and links the receipt that produced them. The first stage is
/// the lowest position: Recepción, by the seed, but read from the tenant's own pipeline.
/// </summary>
public interface ICandidateDirectory
{
    Task<CandidateView> CreateAsync(
        CreateCandidateCommand command, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>
/// T-056 and CAN-04. The refusal the wave exists to make possible: a candidate is not created
/// without the privacy notice accepted and versioned. The email falls back to the receipt's sender,
/// because the person wrote it themselves; the name is typed, because a mailbox line is not a name.
/// </summary>
public sealed class CreateCandidateHandler(ICandidateDirectory candidates, IAuditContext auditContext)
{
    public Task<CandidateView> HandleAsync(
        Guid intakeId,
        string? fullName,
        string? email,
        string? phone,
        string? noticeVersion,
        bool? consentAccepted,
        CancellationToken cancellationToken)
    {
        if (consentAccepted != true || string.IsNullOrWhiteSpace(noticeVersion))
        {
            throw new DomainException(
                ErrorCodes.ConsentRequired,
                "The privacy notice must be accepted, with its version, before a candidate exists.",
                field: "noticeVersion");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The candidate needs a name.",
                field: "fullName");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Creating a candidate has an actor; the endpoint is not guarded.");

        return candidates.CreateAsync(
            new CreateCandidateCommand(
                intakeId,
                fullName.Trim(),
                string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
                string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
                noticeVersion.Trim()),
            actorId,
            cancellationToken);
    }
}
