using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Notifications;
using Cantera.Application.Storage;
using Cantera.Domain.Common;
using Cantera.Domain.Offers;

namespace Cantera.Application.Contracts;

/// <summary>CTR-04 and PIP-08. What registration answers: the contract, its hash and the vacancy it closed.</summary>
public sealed record ContractView(
    Guid Id,
    Guid ApplicationId,
    Guid FileId,
    string ContentHash,
    DateOnly SignatureDate,
    string SignerName,
    string ContractType,
    DateOnly StartDate,
    Guid? TemplateId,
    DateOnly? EndDate,
    DateTimeOffset RegisteredAt,
    string VacancyStatus,
    short Openings,
    short FilledCount,
    bool RequestFilled,
    string? CandidateName);

public sealed record ContractVerification(
    Guid ContractId,
    bool Matches,
    string RegisteredHash,
    string ComputedHash);

public interface IContractDirectory
{
    Task<ContractView> RegisterAsync(
        Guid applicationId,
        StoredBlob blob,
        DateOnly signatureDate,
        string signerName,
        string contractType,
        DateOnly startDate,
        Guid? templateId,
        DateOnly? endDate,
        Guid registeredBy,
        CancellationToken cancellationToken);

    Task<ContractVerification> VerifyAsync(Guid contractId, CancellationToken cancellationToken);

    Task<ContractView> ReadAsync(Guid contractId, CancellationToken cancellationToken);
}

/// <summary>
/// T-094, CTR-03, CTR-04, CTR-06, CTR-07 and PIP-08. The checklist is complete, the file is a valid
/// document, and one transaction registers the contract, moves the application to Contratado,
/// decrements the opening and closes the vacancy and the request when the last chair is taken.
/// </summary>
public sealed class RegisterContractHandler(
    IDocumentChecklistDirectory checklist,
    ICandidateDocumentDirectory candidateDocuments,
    IContractDirectory contracts,
    IStorage storage,
    IAuditContext auditContext)
{
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "permanent", "temporary", "internship", "other",
    };

    /// <summary>The pre-2.0.6 call site: no template and no end date.</summary>
    public Task<ContractView> HandleAsync(
        Guid applicationId,
        Stream content,
        string? fileName,
        string? mime,
        DateOnly signatureDate,
        string? signerName,
        string? contractType,
        DateOnly startDate,
        CancellationToken cancellationToken) =>
        HandleAsync(
            applicationId,
            content,
            fileName,
            mime,
            signatureDate,
            signerName,
            contractType,
            startDate,
            null,
            null,
            cancellationToken);

    public async Task<ContractView> HandleAsync(
        Guid applicationId,
        Stream content,
        string? fileName,
        string? mime,
        DateOnly signatureDate,
        string? signerName,
        string? contractType,
        DateOnly startDate,
        Guid? templateId,
        DateOnly? endDate,
        CancellationToken cancellationToken)
    {
        if (signatureDate == default || startDate == default)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The contract needs its signature and start dates.", field: "signatureDate");
        }

        if (startDate < signatureDate)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The contract cannot start before it is signed.",
                field: "startDate");
        }

        var signer = (signerName ?? string.Empty).Trim();

        if (signer.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The contract needs the signer's name.", field: "signerName");
        }

        if (!Types.Contains(contractType ?? string.Empty))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The contract type is permanent, temporary, internship or other.",
                field: "contractType");
        }

        // V2-075. A temporary contract names its last day, and a permanent one cannot carry one.
        if (contractType == "temporary")
        {
            if (endDate is null || endDate <= startDate)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "A temporary contract needs its end date after the start.",
                    field: "endDate");
            }
        }
        else
        {
            endDate = null;
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The contract needs its file.", field: "file");
        }

        var documents = await checklist.ReadAsync(applicationId, cancellationToken);

        if (!documents.Complete)
        {
            throw new DomainException(
                ErrorCodes.HiringDocumentsMissing,
                $"The contract is missing: {string.Join(", ", documents.MissingRequired)}.",
                field: "documents");
        }

        // V2-020 and V2-028. The candidate record closes the contract too: a required type pending,
        // rejected or missing has to be fixed before the person is hired, and the candidate gets the
        // missing-documents notice in the outbox.
        var candidateChecklist = await candidateDocuments.ChecklistForApplicationAsync(
            applicationId, cancellationToken);

        if (!candidateChecklist.Complete)
        {
            await candidateDocuments.NotifyMissingAsync(candidateChecklist.CandidateId, cancellationToken);
        }

        CandidateDocumentGate.EnsureComplete(candidateChecklist);

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Registering a contract has an actor; the endpoint is not guarded.");

        var blob = await storage.PutAsync(
            content,
            fileName,
            string.IsNullOrWhiteSpace(mime) ? "application/pdf" : mime,
            cancellationToken);

        return await contracts.RegisterAsync(
            applicationId,
            blob,
            signatureDate,
            signer,
            contractType!,
            startDate,
            templateId,
            endDate,
            actorId,
            cancellationToken);
    }
}

/// <summary>
/// T-098 and CTR-04. The contract the checklist already points at, read back with its hash and the
/// vacancy state it left, so a reload shows the record instead of the registration form.
/// </summary>
public sealed class ReadContractHandler(IContractDirectory contracts)
{
    public Task<ContractView> HandleAsync(Guid contractId, CancellationToken cancellationToken) =>
        contracts.ReadAsync(contractId, cancellationToken);
}

/// <summary>
/// T-095 and CTR-05. Verification is a read of the stored file; a mismatch is CONTRACT_TAMPERED and
/// the registered row is never changed by the check.
/// </summary>
public sealed class VerifyContractHandler(IContractDirectory contracts)
{
    public Task<ContractVerification> HandleAsync(Guid contractId, CancellationToken cancellationToken) =>
        contracts.VerifyAsync(contractId, cancellationToken);
}