using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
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
    IClock clock,
    ISecretProtector protector) : ICandidateDirectory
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

        var email = (command.Email ?? intake.FromAddress).Trim().ToLowerInvariant();

        var blocked = await db.Candidates.AnyAsync(
            candidate => candidate.Blocked && candidate.AnonymizedAt == null && candidate.Email == email,
            cancellationToken);

        if (blocked)
        {
            throw new DomainException(
                ErrorCodes.CandidateBlocked,
                "The candidate is blocked from contact.",
                field: "email");
        }

        var candidate = new Candidate
        {
            TenantId = tenantId,
            SourceChannelId = channelId,
        };

        candidate.Register(command.FullName ?? string.Empty, command.Email ?? intake.FromAddress, command.Phone);
        // G7. The phone is personal contact data: the row keeps AES-GCM ciphertext only.
        candidate.Phone = ProtectedText.ProtectNullable(protector, candidate.Phone);

        var acceptedAt = clock.UtcNow;

        db.Candidates.Add(candidate);

        // V2-012. The portal access is born with the candidate; the CURP hash arrives when the
        // profile does, so the link exists before the person completes the record.
        db.CandidatePortalIdentities.Add(
            CandidatePortalIdentity.Create(tenantId, candidate.Id, curpHash: null, acceptedAt));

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
            ProtectedText.RevealNullable(protector, candidate.Phone),
            candidate.SourceChannelId,
            application.Id,
            vacancyId,
            stage.Id,
            stage.Name);
    }

    public async Task<IReadOnlyList<CandidateSummary>> SearchAsync(
        string? name, string? email, Guid? stageId, Guid? channelId,
        int skip, int take, CancellationToken cancellationToken, Guid? cursor = null)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A candidate search runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var query = db.Candidates.AsNoTracking().Where(candidate => candidate.AnonymizedAt == null);

        if (name is not null)
        {
            query = query.Where(candidate => EF.Functions.ILike(candidate.FullName, $"%{name}%"));
        }

        if (email is not null)
        {
            query = query.Where(candidate => candidate.Email.Contains(email));
        }

        if (stageId is { } stage)
        {
            query = query.Where(candidate =>
                db.Applications.Any(application => application.CandidateId == candidate.Id && application.CurrentStageId == stage));
        }

        if (channelId is { } channel)
        {
            query = query.Where(candidate =>
                db.Applications.Any(application => application.CandidateId == candidate.Id && application.SourceChannelId == channel));
        }

        if (cursor is { } cursorId)
        {
            var key = await db.Candidates.AsNoTracking()
                .Where(candidate => candidate.Id == cursorId)
                .Select(candidate => new { candidate.FullName, candidate.Id })
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.ValidationFailed, "The cursor is not a candidate of this list.", "cursor");

            query = query.Where(candidate => EF.Functions.GreaterThan(
                new ValueTuple<string, Guid>(candidate.FullName, candidate.Id),
                new ValueTuple<string, Guid>(key.FullName, key.Id)));
        }

        var people = await query
            .OrderBy(candidate => candidate.FullName)
            .ThenBy(candidate => candidate.Id)
            .Skip(cursor is null ? skip : 0)
            .Take(take)
            .ToListAsync(cancellationToken);

        var applications = await ApplicationsAsync(people.Select(person => person.Id).ToList(), cancellationToken);

        var channelIds = people
            .Where(person => person.SourceChannelId is not null)
            .Select(person => person.SourceChannelId!.Value)
            .Distinct()
            .ToList();

        var channelNames = await db.PublicationChannels.AsNoTracking()
            .Where(channel => channelIds.Contains(channel.Id))
            .ToDictionaryAsync(channel => channel.Id, channel => channel.Name, cancellationToken);

        var summaries = people
            .Select(person => new CandidateSummary(
                person.Id,
                person.FullName,
                person.Email,
                ProtectedText.RevealNullable(protector, person.Phone),
                person.Blocked,
                person.SourceChannelId,
                person.SourceChannelId is { } source ? channelNames.GetValueOrDefault(source) : null,
                applications.GetValueOrDefault(person.Id) ?? []))
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return summaries;
    }

    public async Task<CandidateDetail?> GetAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A candidate read runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == candidateId && item.AnonymizedAt == null, cancellationToken);

        if (candidate is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var detail = await DetailOfAsync(candidate, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return detail;
    }

    public async Task<CandidateDetail> UpdateContactAsync(
        Guid candidateId,
        string fullName,
        string email,
        string? phone,
        bool? blocked,
        DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A candidate edit runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var candidate = await db.Candidates
            .SingleOrDefaultAsync(item => item.Id == candidateId && item.AnonymizedAt == null, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.");

        candidate.Register(fullName, email, phone);
        candidate.Phone = ProtectedText.ProtectNullable(protector, candidate.Phone);

        if (blocked is { } value)
        {
            candidate.Blocked = value;
        }

        candidate.LastActivityAt = at;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "candidate_email" })
        {
            throw new DomainException(
                ErrorCodes.EmailAlreadyExists,
                "A candidate with that email already exists in this tenant.",
                field: "email");
        }

        var detail = await DetailOfAsync(candidate, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return detail;
    }

    public async Task<MergeResult> MergeAsync(
        Guid survivorId, Guid absorbedId, Guid actorId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A candidate merge runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var survivor = await db.Candidates
            .SingleOrDefaultAsync(item => item.Id == survivorId && item.AnonymizedAt == null, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The survivor candidate does not exist.", field: "survivorId");

        var absorbed = await db.Candidates
            .SingleOrDefaultAsync(item => item.Id == absorbedId && item.AnonymizedAt == null, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.NotFound,
                "The candidate to absorb does not exist or was already merged.",
                field: "absorbedId");

        var survivorVacancies = await db.Applications
            .Where(application => application.CandidateId == survivorId)
            .Select(application => application.VacancyId)
            .ToListAsync(cancellationToken);

        var absorbedApplications = await db.Applications
            .Where(application => application.CandidateId == absorbedId)
            .ToListAsync(cancellationToken);

        var moved = 0;
        var dropped = 0;

        foreach (var application in absorbedApplications)
        {
            if (survivorVacancies.Contains(application.VacancyId))
            {
                // The survivor already has a candidacy for that vacancy; the absorbed one is the
                // same candidacy and keeping both would violate the one-per-vacancy rule.
                db.Applications.Remove(application);
                dropped++;
            }
            else
            {
                application.CandidateId = survivorId;
                survivorVacancies.Add(application.VacancyId);
                moved++;
            }
        }

        var survivorVersions = await db.CandidateConsents
            .Where(consent => consent.CandidateId == survivorId)
            .Select(consent => consent.NoticeVersion)
            .ToListAsync(cancellationToken);

        var absorbedConsents = await db.CandidateConsents
            .Where(consent => consent.CandidateId == absorbedId)
            .ToListAsync(cancellationToken);

        foreach (var consent in absorbedConsents)
        {
            if (survivorVersions.Contains(consent.NoticeVersion))
            {
                db.CandidateConsents.Remove(consent);
            }
            else
            {
                consent.CandidateId = survivorId;
                survivorVersions.Add(consent.NoticeVersion);
            }
        }

        var intakesMoved = await db.Intakes
            .Where(intake => intake.CandidateId == absorbedId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(intake => intake.CandidateId, survivorId),
                cancellationToken);

        await db.CandidateEvents
            .Where(entry => entry.CandidateId == absorbedId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(entry => entry.CandidateId, survivorId),
                cancellationToken);

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = tenantId,
            CandidateId = survivorId,
            Kind = "merged",
            ActorId = actorId,
            Payload = new JsonObject
            {
                ["absorbedId"] = absorbedId.ToString("D"),
                ["applicationsMoved"] = moved,
                ["applicationsDropped"] = dropped,
                ["intakesMoved"] = intakesMoved,
            },
        });

        absorbed.Anonymize(at);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new MergeResult(survivorId, absorbedId, moved, dropped, intakesMoved);
    }

    private async Task<CandidateDetail> DetailOfAsync(Candidate candidate, CancellationToken cancellationToken)
    {
        var applications = await ApplicationsAsync([candidate.Id], cancellationToken);

        var events = await db.CandidateEvents.AsNoTracking()
            .Where(entry => entry.CandidateId == candidate.Id)
            .OrderBy(entry => entry.OccurredAt)
            .ToListAsync(cancellationToken);

        var actorIds = events
            .Where(entry => entry.ActorId is not null)
            .Select(entry => entry.ActorId!.Value)
            .Distinct()
            .ToList();

        var actors = await db.UserAccounts.AsNoTracking()
            .Where(user => actorIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        var sourceName = candidate.SourceChannelId is { } source
            ? await db.PublicationChannels.AsNoTracking()
                .Where(channel => channel.Id == source)
                .Select(channel => channel.Name)
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        return new CandidateDetail(
            candidate.Id,
            candidate.FullName,
            candidate.Email,
            ProtectedText.RevealNullable(protector, candidate.Phone),
            candidate.Blocked,
            candidate.SourceChannelId,
            sourceName,
            candidate.AnonymizedAt,
            applications.GetValueOrDefault(candidate.Id) ?? [],
            events
                .Select(entry => new CandidateEventView(
                    entry.Kind,
                    entry.OccurredAt,
                    entry.ActorId,
                    entry.ActorId is { } actor ? actors.GetValueOrDefault(actor) : null,
                    entry.Payload.ToJsonString()))
                .ToList());
    }

    private async Task<Dictionary<Guid, List<CandidateApplicationView>>> ApplicationsAsync(
        List<Guid> candidateIds, CancellationToken cancellationToken)
    {
        if (candidateIds.Count == 0)
        {
            return [];
        }

        var rows = await (
            from application in db.Applications.AsNoTracking()
            join stage in db.PipelineStages.AsNoTracking() on application.CurrentStageId equals stage.Id
            join channel in db.PublicationChannels.AsNoTracking() on application.SourceChannelId equals channel.Id
            where candidateIds.Contains(application.CandidateId)
            orderby application.CurrentSince
            select new
            {
                application.Id,
                application.CandidateId,
                application.VacancyId,
                StageId = stage.Id,
                Stage = stage.Name,
                application.Status,
                application.CurrentSince,
                application.ScreeningResult,
                application.SourceChannelId,
                Channel = channel.Name,
                application.NeedsReview,
            }).ToListAsync(cancellationToken);

        var vacancyIds = rows.Select(row => row.VacancyId).Distinct().ToList();
        var vacancies = await db.Vacancies.AsNoTracking()
            .Where(vacancy => vacancyIds.Contains(vacancy.Id))
            .ToListAsync(cancellationToken);

        var titles = vacancies.ToDictionary(vacancy => vacancy.Id, vacancy => vacancy.TemplateSnapshot.Name);

        var result = new Dictionary<Guid, List<CandidateApplicationView>>();

        foreach (var row in rows)
        {
            if (!result.TryGetValue(row.CandidateId, out var list))
            {
                list = [];
                result[row.CandidateId] = list;
            }

            list.Add(new CandidateApplicationView(
                row.Id,
                row.VacancyId,
                titles.GetValueOrDefault(row.VacancyId, "Vacante"),
                row.StageId,
                row.Stage,
                row.Status == ApplicationStatus.Active ? "active" : "closed",
                row.CurrentSince,
                row.ScreeningResult is { } screening ? WordOf(screening) : null,
                row.SourceChannelId,
                row.Channel,
                row.NeedsReview));
        }

        return result;
    }

    private static string WordOf(ScreeningResult result) => result switch
    {
        ScreeningResult.Passed => "passed",
        ScreeningResult.Failed => "failed",
        _ => "unknown",
    };
}
