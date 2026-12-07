using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Application.Pipeline;
using Cantera.Domain.Candidates;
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
    public async Task<FinalistComparison> FinalistsAsync(Guid vacancyId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A comparison runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == vacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var finalistStage = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Key == "finalist", cancellationToken)
            ?? throw new DomainException(ErrorCodes.Conflict, "The tenant has no finalist stage.");

        var rows = await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join channel in db.PublicationChannels.AsNoTracking() on application.SourceChannelId equals channel.Id
            where application.VacancyId == vacancyId
                && application.CurrentStageId == finalistStage.Id
                && application.Status == ApplicationStatus.Active
            select new
            {
                application.Id,
                application.CandidateId,
                candidate.FullName,
                candidate.Email,
                application.CurrentSince,
                application.ScreeningResult,
                application.NeedsReview,
                application.SourceChannelId,
                Channel = channel.Name,
            }).ToListAsync(cancellationToken);

        var ids = rows.Select(row => row.Id).ToList();

        // V2-062. The finalist is a state on the application, so the comparison shows it next to the
        // attributes and the screen can propose it without a second call.
        var finalists = await db.Finalists.AsNoTracking()
            .Where(finalist => ids.Contains(finalist.ApplicationId))
            .Select(finalist => new { finalist.ApplicationId, finalist.Id, finalist.Status })
            .ToDictionaryAsync(row => row.ApplicationId, row => row, cancellationToken);

        var interviewCounts = await db.Interviews.AsNoTracking()
            .Where(interview => ids.Contains(interview.ApplicationId))
            .GroupBy(interview => interview.ApplicationId)
            .Select(group => new { ApplicationId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.ApplicationId, row => row.Count, cancellationToken);

        var feedbackRows = await (
            from feedback in db.InterviewFeedbacks.AsNoTracking()
            join interview in db.Interviews.AsNoTracking() on feedback.InterviewId equals interview.Id
            where ids.Contains(interview.ApplicationId)
            select new
            {
                interview.ApplicationId,
                feedback.InterviewId,
                feedback.InterviewerId,
                feedback.Version,
                feedback.WeightedScore,
            }).ToListAsync(cancellationToken);

        var scores = feedbackRows
            .GroupBy(row => new { row.ApplicationId, row.InterviewId, row.InterviewerId })
            .Select(group => group.OrderByDescending(row => row.Version).First())
            .Where(row => row.WeightedScore.HasValue)
            .GroupBy(row => row.ApplicationId)
            .ToDictionary(
                group => group.Key,
                group => (decimal?)decimal.Round(
                    group.Average(row => row.WeightedScore!.Value), 2, MidpointRounding.AwayFromZero));

        var now = clock.UtcNow;

        var columns = rows
            .Select(row => new FinalistColumn(
                row.Id,
                row.CandidateId,
                row.FullName,
                row.Email,
                row.ScreeningResult is { } screening ? PipelineWords.ScreeningToDatabase(screening) : null,
                scores.GetValueOrDefault(row.Id),
                Math.Max(0, (int)Math.Floor((now - row.CurrentSince).TotalDays)),
                row.SourceChannelId,
                row.Channel,
                interviewCounts.GetValueOrDefault(row.Id),
                row.NeedsReview,
                finalists.TryGetValue(row.Id, out var finalist) ? finalist.Id : null,
                finalists.TryGetValue(row.Id, out var state) ? Finalist.WordOf(state.Status) : null))
            .OrderByDescending(column => column.WeightedScore ?? -1m)
            .ThenBy(column => column.CandidateName)
            .ToList();

        await transaction.CommitAsync(cancellationToken);

        return new FinalistComparison(vacancy.Id, vacancy.TemplateSnapshot.Name, columns.Count, columns);
    }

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
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var columns = stages
            .Select(stage => new PipelineColumn(
                stage.Id,
                stage.Key,
                stage.Name,
                PipelineWords.ToDatabase(stage.Kind),
                stage.Position,
                rows
                    .Where(row => row.CurrentStageId == stage.Id)
                    .Select(row =>
                    {
                        var businessDays = BusinessDays.Between(
                            DateOnly.FromDateTime(row.CurrentSince.UtcDateTime), today);
                        var overdueDays = Math.Max(0, businessDays - stage.SlaDays);

                        return new PipelineCard(
                            row.Id,
                            row.CandidateId,
                            row.FullName,
                            row.Email,
                            Math.Max(0, (int)Math.Floor((now - row.CurrentSince).TotalDays)),
                            row.ScreeningResult is { } screening ? PipelineWords.ScreeningToDatabase(screening) : null,
                            row.NeedsReview,
                            row.SourceChannelId,
                            row.Channel,
                            overdueDays > 0,
                            overdueDays);
                    })
                    .ToList()))
            .ToList();

        var overdue = columns.Sum(column => column.Cards.Count(card => card.Overdue));

        await transaction.CommitAsync(cancellationToken);

        return new VacancyPipeline(vacancy.Id, vacancy.TemplateSnapshot.Name, rows.Count, overdue, columns);
    }
}
