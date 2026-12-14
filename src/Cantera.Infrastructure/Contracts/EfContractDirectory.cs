using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Application.Notifications;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Clients;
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
    INotifier notifier,
    IProcessEventWriter? processEvents = null) : IContractDirectory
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

        var candidateName = await db.Candidates.AsNoTracking()
            .Where(candidate => candidate.Id == application.CandidateId)
            .Select(candidate => candidate.FullName)
            .SingleOrDefaultAsync(cancellationToken);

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
            contract.ContractTemplateId,
            contract.EndDate,
            contract.RegisteredAt,
            VacancyWord.Of(vacancy.Status),
            vacancy.Openings,
            vacancy.FilledCount,
            request?.Status == RequestStatus.Filled,
            candidateName);
    }

    public async Task<ContractView> RegisterAsync(
        Guid applicationId,
        StoredBlob blob,
        DateOnly signatureDate,
        string signerName,
        string contractType,
        DateOnly startDate,
        Guid? templateId,
        DateOnly? endDate,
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

        // V2-073. The contract is registered from the appointment the candidate signed at.
        var appointment = await db.SigningAppointments
            .SingleOrDefaultAsync(
                row => row.ApplicationId == applicationId && row.Status == SigningStatus.Scheduled,
                cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.SigningAppointmentRequired,
                "The contract is registered from a scheduled signing appointment.",
                field: "signingAppointment");

        if (templateId is { } wanted)
        {
            var template = await db.ContractTemplates.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == wanted, cancellationToken)
                ?? throw new DomainException(ErrorCodes.NotFound, "The contract template does not exist.");

            if (!template.Active)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed, "The contract template is retired.", field: "templateId");
            }

            if (ClosingWords.ToDatabase(template.ContractType) != contractType)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The contract template must be of the same type as the contract.",
                    field: "templateId");
            }
        }
        else if (await db.ContractTemplates.AsNoTracking().AnyAsync(
                     row => row.Active && row.ContractType == ClosingWords.ContractFromDatabase(contractType),
                     cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.ContractTemplateRequired,
                "The tenant keeps a contract template of this type; name it when registering.",
                field: "templateId");
        }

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
            ContractTemplateId = templateId,
            EndDate = endDate,
            RegisteredBy = registeredBy,
        };

        db.Contracts.Add(contract);

        var at = clock.UtcNow;
        application.MoveTo(hiredStage.Id, at);

        // V2-073 and V2-075. The contract completes its appointment and the person joins the roster
        // from the vacancy; a temporary contract leaves its last day scheduled on the employee.
        appointment.Complete(at);

        var candidateRow = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidateRow is not null && !await db.Employees.AnyAsync(
                row => row.WorkEmail == candidateRow.Email, cancellationToken))
        {
            var employee = new Domain.Org.Employee
            {
                TenantId = tenantId,
                EmployeeNumber = $"EMP-{applicationId:N}"[^12..].ToUpperInvariant(),
                FullName = candidateRow.FullName,
                WorkEmail = candidateRow.Email,
                PositionId = vacancy.PositionId,
                UnitId = vacancy.UnitId,
                HireDate = startDate,
            };

            if (endDate is { } ends)
            {
                if (ends < DateOnly.FromDateTime(at.UtcDateTime))
                {
                    employee.Terminate(
                        Domain.Org.TerminationKind.Involuntary,
                        ends,
                        "Fin del contrato temporal.",
                        DateOnly.FromDateTime(at.UtcDateTime));
                }
                else
                {
                    employee.ScheduleTermination(
                        Domain.Org.TerminationKind.Involuntary,
                        ends,
                        "Fin del contrato temporal.",
                        DateOnly.FromDateTime(at.UtcDateTime));
                }
            }

            db.Employees.Add(employee);
        }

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

        // V2-115 and V2-117. A hire from an accepted submission becomes a placement with its fee,
        // using the client's percentage or the tenant default and keeping that snapshot.
        var acceptedSubmission = await db.ClientSubmissions
            .SingleOrDefaultAsync(
                row => row.ApplicationId == applicationId && row.Status == ClientSubmissionStatus.Accepted,
                cancellationToken);

        if (acceptedSubmission is not null)
        {
            var profile = await db.ClientProfiles.AsNoTracking()
                .SingleOrDefaultAsync(
                    row => row.OrganizationId == acceptedSubmission.OrganizationId, cancellationToken);

            var percentage = profile?.FeePercentage ?? 15m;

            var offer = await db.Offers.AsNoTracking()
                .SingleOrDefaultAsync(row => row.ApplicationId == applicationId, cancellationToken);

            var salary = offer?.SalaryMonthly ?? 0m;

            db.Placements.Add(new Placement
            {
                TenantId = tenantId,
                ApplicationId = applicationId,
                SubmissionId = acceptedSubmission.Id,
                OrganizationId = acceptedSubmission.OrganizationId,
                CandidateId = application.CandidateId,
                VacancyId = vacancy.Id,
                StartDate = startDate,
                SalaryMonthly = salary,
                FeePercentage = percentage,
                FeeAmount = Math.Round(salary * percentage / 100m, 2, MidpointRounding.AwayFromZero),
                CreatedAt = at,
            });

            var sentBy = await db.UserAccounts.AsNoTracking()
                .Where(user => user.Id == acceptedSubmission.SentBy)
                .Select(user => user.Email)
                .SingleOrDefaultAsync(cancellationToken);

            var clientEmails = await (
                from membership in db.OrganizationMemberships.AsNoTracking()
                join user in db.UserAccounts.AsNoTracking() on membership.UserId equals user.Id
                where membership.OrganizationId == acceptedSubmission.OrganizationId
                    && membership.Active
                    && user.Active
                select user.Email).Distinct().ToListAsync(cancellationToken);

            var recipients = clientEmails
                .Append(sentBy ?? string.Empty)
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => new RequestNotification(
                    NotificationKeys.PlacementCreated, email, applicationId))
                .ToList();

            await notifier.QueueAsync(recipients, cancellationToken);
        }

        if (processEvents is not null)
        {
            try
            {
                await processEvents.WriteAsync(
                    entity: "application",
                    entityId: applicationId,
                    action: "contract.registered",
                    organizationId: null,
                    data: new
                    {
                        contractId = contract.Id,
                        contractType,
                        startDate,
                        endDate,
                        vacancyId = vacancy.Id,
                    },
                    cancellationToken);
            }
            catch (DbUpdateException failure) when (IsOccupiedChair(failure))
            {
                throw OccupiedChair();
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.Conflict, "The application already has a contract.");
        }
        catch (DbUpdateException failure) when (IsOccupiedChair(failure))
        {
            throw OccupiedChair();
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
            contract.ContractTemplateId,
            contract.EndDate,
            contract.RegisteredAt,
            VacancyWord.Of(vacancy.Status),
            vacancy.Openings,
            vacancy.FilledCount,
            requestFilled,
            candidate?.FullName);
    }

    /// <summary>The single-headcount guard raises a check violation; the screen needs a code, not a 500.</summary>
    private static bool IsOccupiedChair(DbUpdateException failure) =>
        failure.InnerException is PostgresException { ConstraintName: "employee_single_headcount" };

    private static DomainException OccupiedChair() =>
        new(
            ErrorCodes.PositionOccupied,
            "The position already has an active holder; a single-headcount chair cannot receive a second hire.",
            field: "positionId");
}
