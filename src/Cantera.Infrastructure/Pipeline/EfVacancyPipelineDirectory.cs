using Cantera.Application.Abstractions;
using Cantera.Application.Pipeline;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Pipeline;

/// <summary>
/// T-069 and PIP-06. Reads the active applications of one vacancy, joins the person and the source
/// channel, and groups them by the tenant's own stages. Days in stage is computed against the
/// injected clock, so the card and the SLA report cannot disagree about what day it is.
/// </summary>
public sealed class EfVacancyPipelineDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock) : IVacancyPipelineDirectory
{
    public async Task<VacancyPipeline> ReadAsync(Guid vacancyId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A pipeline runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == vacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var stages = await db.PipelineStages.AsNoTracking()
            .OrderBy(stage => stage.Position)
            .ToListAsync(cancellationToken);

        var rows = await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join channel in db.PublicationChannels.AsNoTracking() on application.SourceChannelId equals channel.Id
            where application.VacancyId == vacancyId && application.Status == ApplicationStatus.Active
            select new
            {
                application.Id,
                application.CandidateId,
                candidate.FullName,
                candidate.Email,
                application.CurrentStageId,
                application.CurrentSince,
                application.ScreeningResult,
                application.NeedsReview,
                application.SourceChannelId,
                Channel = channel.Name,
            }).ToListAsync(cancellationToken);

        var now = clock.UtcNow;

        var columns = stages
            .Select(stage => new PipelineColumn(
                stage.Id,
                stage.Key,
                stage.Name,
                PipelineWords.ToDatabase(stage.Kind),
                stage.Position,
                rows
                    .Where(row => row.CurrentStageId == stage.Id)
                    .Select(row => new PipelineCard(
                        row.Id,
                        row.CandidateId,
                        row.FullName,
                        row.Email,
                        Math.Max(0, (int)Math.Floor((now - row.CurrentSince).TotalDays)),
                        row.ScreeningResult is { } screening ? PipelineWords.ScreeningToDatabase(screening) : null,
                        row.NeedsReview,
                        row.SourceChannelId,
                        row.Channel))
                    .ToList()))
            .ToList();

        await transaction.CommitAsync(cancellationToken);

        return new VacancyPipeline(vacancy.Id, vacancy.TemplateSnapshot.Name, rows.Count, columns);
    }
}
