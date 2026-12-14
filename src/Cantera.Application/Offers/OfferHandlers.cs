using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Offers;

namespace Cantera.Application.Offers;

/// <summary>OFF-01. What the offer screen sends and what it reads back, with the band that explains it.</summary>
public sealed record CreateOfferCommand(
    decimal? SalaryMonthly,
    DateOnly StartDate,
    string? ContractType,
    string? Benefits,
    string? OverrideReason = null);

public sealed record OfferView(
    Guid Id,
    Guid ApplicationId,
    decimal SalaryMonthly,
    DateOnly StartDate,
    string ContractType,
    string? Benefits,
    string? BandOverrideReason,
    string Status,
    DateOnly? ExpiresOn,
    DateTimeOffset? RespondedAt,
    string? ResponseEvidence,
    decimal BandMin,
    decimal BandMax,
    string? CandidateName);

public interface IOfferDirectory
{
    Task<OfferView> CreateAsync(
        Guid applicationId,
        CreateOfferCommand command,
        Guid actorId,
        bool canOverride,
        CancellationToken cancellationToken);

    Task<OfferView> ReadAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<OfferView> ReadByIdAsync(Guid offerId, CancellationToken cancellationToken);

    Task<OfferView> ExtendAsync(Guid offerId, DateOnly? expiresOn, CancellationToken cancellationToken);

    Task<OfferView> RespondAsync(
        Guid offerId, string response, string evidence, CancellationToken cancellationToken);

    Task<OfferLetter> LetterAsync(Guid offerId, CancellationToken cancellationToken);
}

/// <summary>
/// T-087 and OFF-01. A missing salary is not a missing offer: it is the midpoint of the band the
/// vacancy froze, so the recruiter starts from a number the template already approved.
/// </summary>
public sealed class CreateOfferHandler(IOfferDirectory offers, IAuditContext auditContext)
{
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "permanent", "temporary", "internship", "other",
    };

    public Task<OfferView> HandleAsync(
        Guid applicationId, CreateOfferCommand command, CancellationToken cancellationToken)
    {
        if (command.StartDate == default)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The offer needs a start date.", field: "startDate");
        }

        if (command.SalaryMonthly is { } salary && salary <= 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The salary is a positive amount.", field: "salaryMonthly");
        }

        if (command.ContractType is { } type && !Types.Contains(type))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The contract type is permanent, temporary, internship or other.",
                field: "contractType");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Creating an offer has an actor; the endpoint is not guarded.");

        var canOverride = auditContext.ActorRole?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(RoleKeys.Approver, StringComparer.Ordinal) == true;

        var overrideReason = string.IsNullOrWhiteSpace(command.OverrideReason)
            ? null
            : command.OverrideReason.Trim();

        if (overrideReason is not null && !canOverride)
        {
            throw new DomainException(
                ErrorCodes.Forbidden,
                "Only an approver can override the salary band.",
                field: "overrideReason");
        }

        return offers.CreateAsync(
            applicationId,
            command with
            {
                ContractType = string.IsNullOrWhiteSpace(command.ContractType) ? "permanent" : command.ContractType,
                Benefits = string.IsNullOrWhiteSpace(command.Benefits) ? null : command.Benefits.Trim(),
                OverrideReason = overrideReason,
            },
            actorId,
            canOverride,
            cancellationToken);
    }
}

/// <summary>OFF-01 and OFF-04. The screen reopens on the offer that already belongs to the application.</summary>
public sealed class ReadOfferHandler(IOfferDirectory offers)
{
    public Task<OfferView> HandleAsync(Guid applicationId, CancellationToken cancellationToken) =>
        offers.ReadAsync(applicationId, cancellationToken);
}

/// <summary>OFF-04. The same offer, read by its own id, for a link that already carries it.</summary>
public sealed class ReadOfferByIdHandler(IOfferDirectory offers)
{
    public Task<OfferView> HandleAsync(Guid offerId, CancellationToken cancellationToken) =>
        offers.ReadByIdAsync(offerId, cancellationToken);
}

/// <summary>OFF-03. Extending is its own action; a past date is refused where the clock is known.</summary>
public sealed class ExtendOfferHandler(IOfferDirectory offers)
{
    public Task<OfferView> HandleAsync(Guid offerId, DateOnly? expiresOn, CancellationToken cancellationToken) =>
        offers.ExtendAsync(offerId, expiresOn, cancellationToken);
}
/// <summary>
/// OFF-04. A response is accepted or declined with evidence; the clock decides whether the offer is
/// still open, and the expired state is written before the refusal is returned.
/// </summary>
public sealed class RespondOfferHandler(IOfferDirectory offers)
{
    public Task<OfferView> HandleAsync(
        Guid offerId, string? response, string? evidence, CancellationToken cancellationToken)
    {
        var answer = (response ?? string.Empty).Trim().ToLowerInvariant();

        if (answer is not ("accepted" or "declined"))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The response is accepted or declined.", field: "response");
        }

        var proof = (evidence ?? string.Empty).Trim();

        if (proof.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A response needs its evidence: the email, the note or the call that recorded it.",
                field: "evidence");
        }

        return offers.RespondAsync(offerId, answer, proof, cancellationToken);
    }
}
/// <summary>OFF-05. The letter exists only once the offer was extended; a draft has nothing to send.</summary>
public sealed class OfferLetterHandler(IOfferDirectory offers)
{
    public Task<OfferLetter> HandleAsync(Guid offerId, CancellationToken cancellationToken) =>
        offers.LetterAsync(offerId, cancellationToken);
}