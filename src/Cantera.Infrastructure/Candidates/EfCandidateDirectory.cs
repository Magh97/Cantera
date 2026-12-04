using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// T-056, CAN-01, CAN-02 and CAN-04. One transaction creates the candidate, the consent, the
/// application in the tenant's first stage and the timeline event, and points the receipt at the
/// candidate. A receipt already linked, an email already used or an application that already exists
/// is refused by the rule or by the index, and nothing half-written stays behind.
/// </summary>
public sealed class EfCandidateDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock) : ICandidateDirectory
{
    public async Task<CandidateView> CreateAsync(
        CreateCandidateCommand command, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A candidate lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var intake = await db.Intakes
            .SingleOrDefaultAsync(candidate => candidate.Id == command.IntakeId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The intake does not exist.", field: "intakeId");

        if (intake.CandidateId is not null)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The intake already became a candidate.",
                field: "intakeId");
        }

        if (intake.Status != IntakeStatus.Routed || intake.VacancyId is not { } vacancyId || intake.SourceChannelId is not { } channelId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The intake is not routed to a vacancy, so no application can be opened.",
                field: "intakeId");
        }

        var stage = await db.PipelineStages
            .OrderBy(candidate => candidate.Position)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.Conflict,
                "The tenant has no pipeline stages. Run the catalogue seed.");

        var candidate = new Candidate
        {
            TenantId = tenantId,
            SourceChannelId = channelId,
        };

        candidate.Register(command.FullName ?? string.Empty, command.Email ?? intake.FromAddress, command.Phone);

        var acceptedAt = clock.UtcNow;

        db.Candidates.Add(candidate);

        db.CandidateConsents.Add(new CandidateConsent
        {
            TenantId = tenantId,
            CandidateId = candidate.Id,
            NoticeVersion = command.NoticeVersion,
            AcceptedAt = acceptedAt,
            Evidence = $"Aceptado en la recepción {intake.Id} por la cuenta {actorId}.",
        });

        var application = new CandidateApplication
        {
            TenantId = tenantId,
            VacancyId = vacancyId,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channelId,
        };

        db.Applications.Add(application);

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = tenantId,
            CandidateId = candidate.Id,
            Kind = "created",
            ActorId = actorId,
            Payload = new JsonObject
            {
                ["intakeId"] = intake.Id.ToString("D"),
                ["vacancyId"] = vacancyId.ToString("D"),
                ["channelId"] = channelId.ToString("D"),
            },
        });

        intake.CandidateId = candidate.Id;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            throw unique.ConstraintName switch
            {
                "candidate_email" => new DomainException(
                    ErrorCodes.EmailAlreadyExists,
                    "A candidate with that email already exists in this tenant.",
                    field: "email"),
                "application_once" => new DomainException(
                    ErrorCodes.Conflict,
                    "The candidate already has an application for this vacancy."),
                _ => new DomainException(ErrorCodes.Conflict, "The candidate could not be created."),
            };
        }

        await transaction.CommitAsync(cancellationToken);

        return new CandidateView(
            candidate.Id,
            candidate.FullName,
            candidate.Email,
            candidate.Phone,
            candidate.SourceChannelId,
            application.Id,
            vacancyId,
            stage.Id,
            stage.Name);
    }
}
