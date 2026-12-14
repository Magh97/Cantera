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

    Task<IReadOnlyList<CandidateSummary>> SearchAsync(
        string? name, string? email, Guid? stageId, Guid? channelId,
        int skip, int take, CancellationToken cancellationToken, Guid? cursor = null);

    Task<CandidateDetail?> GetAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<CandidateDetail> UpdateContactAsync(
        Guid candidateId,
        string fullName,
        string email,
        string? phone,
        bool? blocked,
        DateTimeOffset at,
        CancellationToken cancellationToken);

    Task<MergeResult> MergeAsync(
        Guid survivorId, Guid absorbedId, Guid actorId, DateTimeOffset at, CancellationToken cancellationToken);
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

/// <summary>CAN-01 and CAN-08. Reading a candidate by identifier, or the refusal when it is gone.</summary>
public sealed class CandidateQueries(ICandidateDirectory candidates)
{
    public Task<IReadOnlyList<CandidateSummary>> SearchAsync(
        string? name, string? email, Guid? stageId, Guid? channelId,
        int skip, int take, CancellationToken cancellationToken, Guid? cursor = null) =>
        candidates.SearchAsync(
            string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            stageId,
            channelId,
            Math.Max(0, skip),
            Math.Clamp(take, 1, 200),
            cancellationToken,
            cursor);

    public async Task<CandidateDetail> GetAsync(Guid candidateId, CancellationToken cancellationToken) =>
        await candidates.GetAsync(candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.");
}

/// <summary>CAN-02. Contact edits keep the same three-state patch the rest of the product uses.</summary>
public sealed class UpdateCandidateHandler(ICandidateDirectory candidates, IClock clock)
{
    public async Task<CandidateDetail> HandleAsync(
        Guid candidateId, CandidateContactPatch patch, CancellationToken cancellationToken)
    {
        var current = await candidates.GetAsync(candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.");

        var fullName = patch.FullName.IsSet ? patch.FullName.Value : current.FullName;

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The candidate needs a name.", field: "fullName");
        }

        var email = patch.Email.IsSet ? patch.Email.Value : current.Email;

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The candidate needs an email; it is the identity among living records.",
                field: "email");
        }

        var phone = patch.Phone.IsSet ? patch.Phone.Value : current.Phone;
        var blocked = patch.Blocked.IsSet ? patch.Blocked.Value : (bool?)null;

        return await candidates.UpdateContactAsync(
            candidateId,
            fullName.Trim(),
            email.Trim(),
            phone?.Trim(),
            blocked,
            clock.UtcNow,
            cancellationToken);
    }
}

/// <summary>
/// CAN-03. Two records of one person become one: the survivor keeps the readable row and the
/// history moves to it. A candidate does not merge into itself, and an anonymised record cannot be
/// the survivor of a merge.
/// </summary>
public sealed class MergeCandidatesHandler(ICandidateDirectory candidates, IAuditContext auditContext, IClock clock)
{
    public Task<MergeResult> HandleAsync(Guid survivorId, Guid absorbedId, CancellationToken cancellationToken)
    {
        if (survivorId == absorbedId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A candidate cannot be merged into itself.",
                field: "absorbedId");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A merge has an actor; the endpoint is not guarded.");

        return candidates.MergeAsync(survivorId, absorbedId, actorId, clock.UtcNow, cancellationToken);
    }
}

/// <summary>CAN-05. Anonymise the person, delete the stored files and keep the history.</summary>
public sealed record CandidateEraseView(Guid Id, DateTimeOffset AnonymizedAt);

public interface ICandidateEraser
{
    Task<CandidateEraseView> EraseAsync(Guid candidateId, CancellationToken cancellationToken);
}

public sealed class EraseCandidateHandler(ICandidateEraser eraser)
{
    public Task<CandidateEraseView> HandleAsync(Guid candidateId, CancellationToken cancellationToken) =>
        eraser.EraseAsync(candidateId, cancellationToken);
}