using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Application.Notifications;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Contracts;

/// <summary>
/// T-094 and PIP-08. The contract, the file's hash, the application's move to Contratado, the
/// vacancy's opening and the request's closure are one transaction. A failure leaves none of them.
/// </summary>
public sealed class EfContractDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock,
    IStorage storage,
    INotifier notifier) : IContractDirectory
{
    public async Task<ContractVerification> VerifyAsync(Guid contractId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A contract lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var contract = await db.Contracts.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == contractId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The contract does not exist.");

        var file = await db.StoredFiles.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == contract.FileId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The contract file does not exist.");

        string computed;

        await using (var stream = await storage.OpenReadAsync(file.StorageKey, cancellationToken))
        {
            computed = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
        }

        await transaction.CommitAsync(cancellationToken);

        if (!string.Equals(computed, contract.ContentHash, StringComparison.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ContractTampered,
                $"The stored file does not match the registered hash ({contract.ContentHash} vs {computed}).",
                field: "contentHash");
        }

        return new ContractVerification(contract.Id, true, contract.ContentHash, computed);
    }

    public async Task<ContractView> ReadAsync(Guid contractId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A contract lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var contract = await db.Contracts.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == contractId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The contract does not exist.");

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == contract.ApplicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var request = await db.HeadcountRequests.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == vacancy.RequestId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ContractView(
            contract.Id,
            contract.ApplicationId,
            contract.FileId,
            contract.ContentHash,
            contract.SignatureDate,
            contract.SignerName,
            ClosingWords.ToDatabase(contract.ContractType),
            contract.StartDate,
            contract.RegisteredAt,
            VacancyWord.Of(vacancy.Status),
            vacancy.Openings,
            vacancy.FilledCount,
            request?.Status == RequestStatus.Filled);
    }

    public async Task<ContractView> RegisterAsync(
        Guid applicationId,
        StoredBlob blob,
        DateOnly signatureDate,
        string signerName,
        string contractType,
        DateOnly startDate,
        Guid registeredBy,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A contract lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var alreadyRegistered = await db.Contracts
            .AnyAsync(contract => contract.ApplicationId == applicationId, cancellationToken);

        if (alreadyRegistered)
        {
            throw new DomainException(ErrorCodes.Conflict, "The application already has a contract.");
        }

        var hiredStage = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Key == "hired", cancellationToken)
            ?? throw new DomainException(ErrorCodes.Conflict, "The tenant has no hired stage.");

        var existingFileId = await db.StoredFiles
            .Where(file => file.Sha256 == blob.Sha256)
            .Select(file => (Guid?)file.Id)
            .SingleOrDefaultAsync(cancellationToken);

        Guid fileId;

        if (existingFileId is { } known)
        {
            fileId = known;
        }
        else
        {
            var file = new StoredFile
            {
                TenantId = tenantId,
                StorageKey = blob.StorageKey,
                Sha256 = blob.Sha256,
                SizeBytes = blob.SizeBytes,
                Mime = blob.Mime,
                OriginalName = blob.OriginalName,
                UploadedBy = registeredBy,
            };

            db.StoredFiles.Add(file);
            fileId = file.Id;
        }

        var contract = new Contract
        {
            TenantId = tenantId,
            ApplicationId = applicationId,
            FileId = fileId,
            ContentHash = blob.Sha256,
            SignatureDate = signatureDate,
            SignerName = signerName,
            ContractType = ClosingWords.ContractFromDatabase(contractType),
            StartDate = startDate,
            RegisteredBy = registeredBy,
        };

        db.Contracts.Add(contract);

        var at = clock.UtcNow;
        application.MoveTo(hiredStage.Id, at);

        vacancy.RegisterHire();

        var requestFilled = false;

        if (vacancy.Status == VacancyStatus.ClosedFilled)
        {
            var request = await db.HeadcountRequests
                .SingleOrDefaultAsync(candidate => candidate.Id == vacancy.RequestId, cancellationToken);

            if (request is not null)
            {
                request.MarkFilled();
                requestFilled = true;
            }
        }

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = tenantId,
            CandidateId = application.CandidateId,
            Kind = "hired",
            ActorId = registeredBy,
            Payload = new JsonObject
            {
                ["contractId"] = contract.Id.ToString("D"),
                ["vacancyId"] = vacancy.Id.ToString("D"),
                ["stageId"] = hiredStage.Id.ToString("D"),
            },
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.Conflict, "The application already has a contract.");
        }

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is not null)
        {
            await notifier.QueueAsync(
                [new RequestNotification(NotificationKeys.ContractRegistered, candidate.Email, contract.Id)],
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return new ContractView(
            contract.Id,
            contract.ApplicationId,
            contract.FileId,
            contract.ContentHash,
            contract.SignatureDate,
            contract.SignerName,
            ClosingWords.ToDatabase(contract.ContractType),
            contract.StartDate,
            contract.RegisteredAt,
            VacancyWord.Of(vacancy.Status),
            vacancy.Openings,
            vacancy.FilledCount,
            requestFilled);
    }
}
