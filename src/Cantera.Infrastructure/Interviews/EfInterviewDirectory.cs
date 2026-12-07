using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Interviews;
using Cantera.Application.Notifications;
using Cantera.Domain.Common;
using Cantera.Domain.Interviews;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Interviews;

/// <summary>
/// ITV-01 and ITV-02. The directory writes the interview and its panel in one transaction, and
/// refuses a slot where any panel member already has a scheduled interview that overlaps.
/// </summary>
public sealed class EfInterviewDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock,
    INotifier notifier,
    InterviewEvaluatorResolver? evaluator = null,
    IAuditWriter? audit = null,
    IProcessEventWriter? processEvents = null) : IInterviewDirectory
{
    public async Task<IReadOnlyList<InterviewView>> ListAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var exists = await db.Applications.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == applicationId, cancellationToken);

        if (!exists)
        {
            throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");
        }

        var interviews = await db.Interviews.AsNoTracking()
            .Where(interview => interview.ApplicationId == applicationId)
            .OrderBy(interview => interview.ScheduledAt)
            .ToListAsync(cancellationToken);

        var views = await BuildAsync(interviews, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views;
    }

    public async Task<InterviewView> ScheduleAsync(
        Guid applicationId, ScheduleInterviewCommand command, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var panel = (command.Panel ?? []).Distinct().ToList();

        InterviewStage? stage = null;
        InterviewEvaluatorSuggestion? suggestion = null;

        if (command.StageId is { } stageId)
        {
            var vacancy = await db.Vacancies.AsNoTracking()
                .Where(candidate => candidate.Id == application.VacancyId)
                .Select(candidate => new { candidate.TemplateId, candidate.PositionId })
                .SingleOrDefaultAsync(cancellationToken);

            stage = await db.InterviewStages.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == stageId && candidate.Active, cancellationToken);

            if (stage is null || vacancy is null || stage.TemplateId != vacancy.TemplateId)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The stage does not belong to the template of the vacancy.",
                    field: "stageId");
            }

            suggestion = evaluator is null
                ? null
                : await evaluator.ResolveAsync(vacancy.PositionId, stage.EvaluatorLevel, cancellationToken);
        }

        if (panel.Count == 0)
        {
            if (suggestion?.UserId is { } suggested)
            {
                panel = [suggested];
            }
            else
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The stage has no evaluator in the hierarchy; choose a panel.",
                    field: "panel");
            }
        }

        var manualPanel = suggestion?.UserId is { } expected && !panel.Contains(expected);

        var known = await db.UserAccounts.AsNoTracking()
            .Where(user => panel.Contains(user.Id))
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

        if (known.Count != panel.Count)
        {
            throw new DomainException(
                ErrorCodes.NotFound, "One of the interviewers does not exist in this tenant.", field: "panel");
        }

        var start = command.ScheduledAt;
        var end = start.AddMinutes(command.DurationMin);

        var scheduled = await (
            from existing in db.Interviews.AsNoTracking()
            join member in db.InterviewPanels.AsNoTracking() on existing.Id equals member.InterviewId
            where panel.Contains(member.UserId) && existing.Status == InterviewStatus.Scheduled
            select new { existing.ScheduledAt, existing.DurationMin }).ToListAsync(cancellationToken);

        var conflict = scheduled.FirstOrDefault(slot =>
            slot.ScheduledAt < end && slot.ScheduledAt.AddMinutes(slot.DurationMin) > start);

        if (conflict is not null)
        {
            throw new DomainException(
                ErrorCodes.InterviewConflict,
                $"An interviewer already has an interview from {conflict.ScheduledAt:yyyy-MM-dd HH:mm} to {conflict.ScheduledAt.AddMinutes(conflict.DurationMin):HH:mm}.",
                field: "panel");
        }

        var interview = new Interview
        {
            TenantId = tenantId,
            ApplicationId = application.Id,
            StageId = stage?.Id,
            StageName = stage?.Name,
            ScheduledAt = start,
            DurationMin = command.DurationMin,
            Mode = command.Mode switch
            {
                "in_person" => InterviewMode.InPerson,
                "phone" => InterviewMode.Phone,
                _ => InterviewMode.Video,
            },
            Location = command.Location,
            Status = InterviewStatus.Scheduled,
            CreatedBy = actorId,
        };

        db.Interviews.Add(interview);

        foreach (var userId in panel)
        {
            db.InterviewPanels.Add(new InterviewPanel
            {
                TenantId = tenantId,
                InterviewId = interview.Id,
                UserId = userId,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        if (audit is not null)
        {
            await audit.WriteAsync(
                entity: "interview",
                entityId: interview.Id,
                action: "schedule",
                before: null,
                after: new
                {
                    stage = stage?.Key,
                    stageName = stage?.Name,
                    panel,
                    hierarchy = suggestion?.UserId,
                },
                reason: manualPanel ? "manual panel outside the hierarchy" : null,
                cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "interview",
                entityId: interview.Id,
                action: "interview.scheduled",
                organizationId: null,
                data: new
                {
                    applicationId = interview.ApplicationId,
                    stageId = interview.StageId,
                    stageName = interview.StageName,
                    scheduledAt = interview.ScheduledAt,
                    panel,
                },
                cancellationToken);
        }

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is not null)
        {
            await notifier.QueueAsync(
                [new RequestNotification(NotificationKeys.InterviewScheduled, candidate.Email, interview.Id)],
                cancellationToken);
        }

        var views = await BuildAsync([interview], cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views[0];
    }

    public async Task<InterviewView> ChangeAsync(
        Guid interviewId, ChangeInterviewCommand command, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var interview = await db.Interviews
            .SingleOrDefaultAsync(candidate => candidate.Id == interviewId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview does not exist.");

        var panel = await db.InterviewPanels
            .Where(member => member.InterviewId == interviewId)
            .Select(member => member.UserId)
            .ToListAsync(cancellationToken);

        var at = clock.UtcNow;
        string template;

        if (string.Equals(command.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            var reason = (command.Reason ?? string.Empty).Trim();
            interview.Cancel(reason);

            db.InterviewHistories.Add(History(interview, InterviewChange.Cancelled, reason, actorId, at));
            template = "interview.cancelled";
        }
        else
        {
            var nextAt = command.ScheduledAt ?? interview.ScheduledAt;
            var duration = command.DurationMin ?? interview.DurationMin;
            var mode = ParseMode(command.Mode) ?? interview.Mode;
            var location = command.Location ?? interview.Location;

            if (mode is InterviewMode.InPerson or InterviewMode.Video && string.IsNullOrWhiteSpace(location))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    mode == InterviewMode.InPerson
                        ? "An in-person interview needs a place."
                        : "A video interview needs a link.",
                    field: "location");
            }

            var start = nextAt;
            var end = start.AddMinutes(duration);

            var scheduled = await (
                from existing in db.Interviews.AsNoTracking()
                join member in db.InterviewPanels.AsNoTracking() on existing.Id equals member.InterviewId
                where existing.Id != interviewId
                    && existing.Status == InterviewStatus.Scheduled
                    && panel.Contains(member.UserId)
                select new { existing.ScheduledAt, existing.DurationMin }).ToListAsync(cancellationToken);

            var conflict = scheduled.FirstOrDefault(slot =>
                slot.ScheduledAt < end && slot.ScheduledAt.AddMinutes(slot.DurationMin) > start);

            if (conflict is not null)
            {
                throw new DomainException(
                    ErrorCodes.InterviewConflict,
                    $"An interviewer already has an interview from {conflict.ScheduledAt:yyyy-MM-dd HH:mm} to {conflict.ScheduledAt.AddMinutes(conflict.DurationMin):HH:mm}.",
                    field: "scheduledAt");
            }

            db.InterviewHistories.Add(History(interview, InterviewChange.Rescheduled, command.Reason, actorId, at));
            interview.Reschedule(nextAt, duration, mode, location);
            template = "interview.rescheduled";
        }

        await db.SaveChangesAsync(cancellationToken);

        var emails = await db.UserAccounts.AsNoTracking()
            .Where(user => panel.Contains(user.Id))
            .Select(user => user.Email)
            .ToListAsync(cancellationToken);

        await notifier.QueueAsync(
            emails.Select(email => new RequestNotification(template, email, interview.Id)).ToList(),
            cancellationToken);

        var views = await BuildAsync([interview], cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views[0];
    }

    public async Task<FeedbackView> SubmitFeedbackAsync(
        Guid interviewId, SubmitFeedbackCommand command, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var interview = await db.Interviews
            .SingleOrDefaultAsync(candidate => candidate.Id == interviewId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview does not exist.");

        if (interview.Status is InterviewStatus.Cancelled or InterviewStatus.NoShow)
        {
            throw new DomainException(ErrorCodes.Conflict, "A cancelled or missed interview takes no feedback.");
        }

        var inPanel = await db.InterviewPanels.AsNoTracking()
            .AnyAsync(member => member.InterviewId == interviewId && member.UserId == actorId, cancellationToken);

        if (!inPanel)
        {
            throw new DomainException(ErrorCodes.Forbidden, "Only a panel member submits feedback for this interview.");
        }

        var scores = command.Scores ?? throw new DomainException(ErrorCodes.ValidationFailed, "Feedback needs the five competency scores.", field: "scores");

        var competencies = await db.Competencies.AsNoTracking()
            .Where(competency => competency.Active)
            .OrderBy(competency => competency.Position)
            .ToListAsync(cancellationToken);

        if (competencies.Count == 0)
        {
            throw new DomainException(ErrorCodes.Conflict, "The tenant has no competencies. Run the catalogue seed.");
        }

        foreach (var competency in competencies)
        {
            if (!scores.TryGetPropertyValue(competency.Key, out var score)
                || score is null
                || score.GetValueKind() != JsonValueKind.Number
                || score.GetValue<int>() is < 1 or > 5)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The score for '{competency.Key}' is a whole number from 1 to 5.",
                    field: "scores");
            }
        }

        var known = competencies.Select(competency => competency.Key).ToHashSet(StringComparer.Ordinal);
        var unknown = scores.Select(pair => pair.Key).FirstOrDefault(key => !known.Contains(key));

        if (unknown is not null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, $"'{unknown}' is not a competency of this tenant.", field: "scores");
        }

        var version = (short)((await db.InterviewFeedbacks
            .Where(feedback => feedback.InterviewId == interviewId && feedback.InterviewerId == actorId)
            .Select(feedback => (short?)feedback.Version)
            .MaxAsync(cancellationToken) ?? 0) + 1);

        var feedback = new InterviewFeedback
        {
            TenantId = tenantId,
            InterviewId = interviewId,
            InterviewerId = actorId,
            Version = version,
            Scores = scores,
            WeightedScore = Cantera.Application.Interviews.WeightedScore.Compute(scores, competencies),
            Recommendation = ParseRecommendation(command.Recommendation),
            Comment = command.Comment,
        };

        db.InterviewFeedbacks.Add(feedback);
        await db.SaveChangesAsync(cancellationToken);

        var views = await BuildAsync([interview], cancellationToken);
        var view = views[0].Feedback.Single(candidate => candidate.Id == feedback.Id);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<InterviewEvaluatorSuggestion?> SuggestEvaluatorAsync(
        Guid applicationId, Guid stageId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .Where(candidate => candidate.Id == application.VacancyId)
            .Select(candidate => new { candidate.TemplateId, candidate.PositionId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var stage = await db.InterviewStages.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == stageId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview stage does not exist.");

        if (stage.TemplateId != vacancy.TemplateId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The stage does not belong to the template of the vacancy.",
                field: "stageId");
        }

        var suggestion = evaluator is null
            ? null
            : await evaluator.ResolveAsync(vacancy.PositionId, stage.EvaluatorLevel, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return suggestion;
    }

    public async Task<IReadOnlyList<InterviewProposalView>> ProposalsAsync(
        Guid interviewId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var rows = await db.InterviewProposals.AsNoTracking()
            .Where(proposal => proposal.InterviewId == interviewId)
            .OrderByDescending(proposal => proposal.CreatedAt)
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(proposal => proposal.ProposedBy).Distinct().ToList();
        var names = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows
            .Select(proposal => ProposalView(proposal, names.GetValueOrDefault(proposal.ProposedBy)))
            .ToList();
    }

    public async Task<InterviewProposalView> ProposeAsync(
        Guid interviewId,
        DateTimeOffset scheduledAt,
        string? note,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var interview = await db.Interviews
            .SingleOrDefaultAsync(candidate => candidate.Id == interviewId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview does not exist.");

        if (interview.Status != InterviewStatus.Scheduled)
        {
            throw new DomainException(
                ErrorCodes.Conflict, "Only a scheduled interview takes a new date.", field: "status");
        }

        if (scheduledAt <= now)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The proposed date must be in the future.", field: "scheduledAt");
        }

        var pending = await db.InterviewProposals
            .Where(proposal => proposal.InterviewId == interviewId && proposal.Status == InterviewProposalStatus.Pending)
            .ToListAsync(cancellationToken);

        foreach (var previous in pending)
        {
            previous.Status = InterviewProposalStatus.Superseded;
        }

        var proposal = new InterviewProposal
        {
            TenantId = tenantId,
            InterviewId = interviewId,
            ScheduledAt = scheduledAt,
            Status = InterviewProposalStatus.Pending,
            Reason = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            ProposedBy = actorId,
            CreatedAt = now,
        };

        db.InterviewProposals.Add(proposal);

        var memberEmails = await (
            from member in db.InterviewPanels.AsNoTracking()
            join user in db.UserAccounts.AsNoTracking() on member.UserId equals user.Id
            where member.InterviewId == interviewId && member.UserId != actorId
            select user.Email).ToListAsync(cancellationToken);

        await notifier.QueueAsync(
            memberEmails.Select(email => new RequestNotification(
                NotificationKeys.InterviewProposalProposed, email, proposal.Id)).ToList(),
            cancellationToken);

        if (audit is not null)
        {
            await audit.WriteAsync(
                entity: "interview_proposal",
                entityId: proposal.Id,
                action: "propose",
                before: null,
                after: new { interviewId, scheduledAt },
                reason: proposal.Reason,
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var name = await db.UserAccounts.AsNoTracking()
            .Where(user => user.Id == actorId)
            .Select(user => user.FullName)
            .SingleOrDefaultAsync(cancellationToken);

        return ProposalView(proposal, name);
    }

    public async Task<InterviewProposalView> RespondAsync(
        Guid proposalId,
        string decision,
        string? reason,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var proposal = await db.InterviewProposals
            .SingleOrDefaultAsync(candidate => candidate.Id == proposalId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The proposal does not exist.");

        if (proposal.Status != InterviewProposalStatus.Pending)
        {
            throw new DomainException(
                ErrorCodes.Conflict, "The proposal already has an answer.", field: "status");
        }

        if (proposal.ProposedBy == actorId)
        {
            throw new DomainException(
                ErrorCodes.Forbidden, "The proposer does not answer their own proposal.", field: "actor");
        }

        var interview = await db.Interviews
            .SingleOrDefaultAsync(candidate => candidate.Id == proposal.InterviewId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview does not exist.");

        proposal.RespondedBy = actorId;
        proposal.RespondedAt = now;

        if (decision == "accepted")
        {
            if (interview.Status != InterviewStatus.Scheduled)
            {
                throw new DomainException(
                    ErrorCodes.Conflict, "Only a scheduled interview takes a new date.", field: "status");
            }

            db.InterviewHistories.Add(History(
                interview, InterviewChange.Rescheduled, reason ?? "Proposal accepted", actorId, now));
            interview.Reschedule(proposal.ScheduledAt, interview.DurationMin, interview.Mode, interview.Location);
            proposal.Status = InterviewProposalStatus.Accepted;
        }
        else
        {
            proposal.Status = InterviewProposalStatus.Rejected;
            proposal.Reason = reason;
        }

        if (audit is not null)
        {
            await audit.WriteAsync(
                entity: "interview_proposal",
                entityId: proposal.Id,
                action: "respond",
                before: new { status = "pending" },
                after: new { status = InterviewProposalWords.Status(proposal.Status) },
                reason: reason,
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);

        var proposerEmail = await db.UserAccounts.AsNoTracking()
            .Where(user => user.Id == proposal.ProposedBy)
            .Select(user => user.Email)
            .SingleOrDefaultAsync(cancellationToken);

        await notifier.QueueAsync(
            [new RequestNotification(
                proposal.Status == InterviewProposalStatus.Accepted
                    ? NotificationKeys.InterviewProposalAccepted
                    : NotificationKeys.InterviewProposalRejected,
                proposerEmail ?? string.Empty,
                proposal.Id)],
            cancellationToken);

        if (proposal.Status == InterviewProposalStatus.Accepted)
        {
            var emails = await (
                from member in db.InterviewPanels.AsNoTracking()
                join user in db.UserAccounts.AsNoTracking() on member.UserId equals user.Id
                where member.InterviewId == interview.Id
                select user.Email).ToListAsync(cancellationToken);

            if (emails.Count > 0)
            {
                await notifier.QueueAsync(
                    emails.Select(email => new RequestNotification(
                        NotificationKeys.InterviewRescheduled, email, interview.Id)).ToList(),
                    cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);

        var name = await db.UserAccounts.AsNoTracking()
            .Where(user => user.Id == actorId)
            .Select(user => user.FullName)
            .SingleOrDefaultAsync(cancellationToken);

        return ProposalView(proposal, name);
    }

    private static InterviewProposalView ProposalView(InterviewProposal proposal, string? proposedByName) =>
        new(
            proposal.Id,
            proposal.InterviewId,
            proposal.ScheduledAt,
            InterviewProposalWords.Status(proposal.Status),
            proposal.Reason,
            proposal.ProposedBy,
            proposedByName,
            proposal.CreatedAt,
            proposal.RespondedAt);

    public async Task<IReadOnlyList<InterviewerView>> ListInterviewersAsync(CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var interviewers = await db.UserAccounts.AsNoTracking()
            .Where(user => user.Active)
            .OrderBy(user => user.FullName)
            .Select(user => new InterviewerView(user.Id, user.FullName, user.Email))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return interviewers;
    }

    public async Task<IReadOnlyList<CompetencyView>> ListCompetenciesAsync(CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var competencies = await db.Competencies.AsNoTracking()
            .Where(competency => competency.Active)
            .OrderBy(competency => competency.Position)
            .Select(competency => new CompetencyView(
                competency.Key, competency.Name, competency.Weight, competency.Position))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return competencies;
    }

    public async Task<InterviewView> RecordResultAsync(
        Guid interviewId, string result, string? note, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var interview = await db.Interviews
            .SingleOrDefaultAsync(candidate => candidate.Id == interviewId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview does not exist.");

        var member = await db.InterviewPanels.AsNoTracking()
            .AnyAsync(panel => panel.InterviewId == interviewId && panel.UserId == actorId, cancellationToken);

        if (!member)
        {
            throw new DomainException(
                ErrorCodes.Forbidden,
                "Only a member of the panel records the result of the stage.",
                field: "actor");
        }

        interview.RecordResult(
            result == "passed" ? InterviewResult.Passed : InterviewResult.Failed,
            note,
            actorId,
            now);

        if (audit is not null)
        {
            await audit.WriteAsync(
                entity: "interview",
                entityId: interview.Id,
                action: "result",
                before: new { status = "scheduled" },
                after: new { status = "completed", result, note },
                reason: null,
                cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "interview",
                entityId: interview.Id,
                action: "interview.result",
                organizationId: null,
                data: new
                {
                    applicationId = interview.ApplicationId,
                    stageId = interview.StageId,
                    result,
                    note,
                },
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var list = await ListAsync(interview.ApplicationId, cancellationToken);
        return list.Single(view => view.Id == interviewId);
    }

    public async Task<IReadOnlyList<AgendaEntry>> AgendaAsync(
        DateTimeOffset? from,
        DateTimeOffset? until,
        Guid? interviewerId,
        bool pendingOnly,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var start = from ?? new DateTimeOffset(clock.UtcNow.UtcDateTime.Date, TimeSpan.Zero);
        var end = until ?? start.AddDays(30);

        var rows = await (
            from interview in db.Interviews.AsNoTracking()
            join application in db.Applications.AsNoTracking() on interview.ApplicationId equals application.Id
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            // V2-064. The day also keeps the interviews already answered: the agenda shows their
            // result next to the stage where they belong.
            where (interview.Status == InterviewStatus.Scheduled || interview.Status == InterviewStatus.Completed)
                && interview.ScheduledAt >= start
                && interview.ScheduledAt <= end
                && (!pendingOnly || interview.Result == null)
                && (interviewerId == null || db.InterviewPanels.Any(
                    member => member.InterviewId == interview.Id && member.UserId == interviewerId))
            select new
            {
                Interview = interview,
                application.VacancyId,
                application.CandidateId,
                candidate.FullName,
            }).ToListAsync(cancellationToken);

        var ids = rows.Select(row => row.Interview.Id).ToList();

        var counts = await db.InterviewPanels.AsNoTracking()
            .Where(member => ids.Contains(member.InterviewId))
            .GroupBy(member => member.InterviewId)
            .Select(group => new { InterviewId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.InterviewId, row => row.Count, cancellationToken);

        var panelRows = await (
            from member in db.InterviewPanels.AsNoTracking()
            join user in db.UserAccounts.AsNoTracking() on member.UserId equals user.Id
            where ids.Contains(member.InterviewId)
            select new { member.InterviewId, user.FullName }).ToListAsync(cancellationToken);

        var panels = panelRows
            .GroupBy(row => row.InterviewId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group.Select(row => row.FullName).ToList());

        var vacancyIds = rows.Select(row => row.VacancyId).Distinct().ToList();
        var vacancies = await db.Vacancies.AsNoTracking()
            .Where(vacancy => vacancyIds.Contains(vacancy.Id))
            .ToListAsync(cancellationToken);

        var titles = vacancies.ToDictionary(vacancy => vacancy.Id, vacancy => vacancy.TemplateSnapshot.Name);

        var agenda = rows
            .Select(row => new AgendaEntry(
                row.Interview.Id,
                row.Interview.ApplicationId,
                row.CandidateId,
                row.VacancyId,
                row.FullName,
                titles.GetValueOrDefault(row.VacancyId, "Vacante"),
                row.Interview.ScheduledAt,
                row.Interview.DurationMin,
                InterviewWords.ToDatabase(row.Interview.Mode),
                row.Interview.Location,
                InterviewWords.ToDatabase(row.Interview.Status),
                counts.GetValueOrDefault(row.Interview.Id),
                row.Interview.StageName,
                row.Interview.Result is null
                    ? null
                    : row.Interview.Result == InterviewResult.Passed ? "passed" : "failed",
                panels.GetValueOrDefault(row.Interview.Id) ?? []))
            .OrderBy(entry => entry.ScheduledAt)
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return agenda;
    }

    public async Task<CalendarFile> IcsAsync(Guid interviewId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var interview = await db.Interviews.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == interviewId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview does not exist.");

        var candidate = await (
            from application in db.Applications.AsNoTracking()
            join person in db.Candidates.AsNoTracking() on application.CandidateId equals person.Id
            where application.Id == interview.ApplicationId
            select person.FullName).SingleOrDefaultAsync(cancellationToken) ?? "Candidato";

        var start = interview.ScheduledAt.ToUniversalTime();
        var end = start.AddMinutes(interview.DurationMin);
        var stamp = clock.UtcNow.ToUniversalTime();

        string Escape(string value) => value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r\n", "\\n", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

        var lines = new List<string>
        {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//Cantera//Entrevistas//ES",
            "CALSCALE:GREGORIAN",
            "BEGIN:VEVENT",
            $"UID:{interview.Id:D}@cantera",
            $"DTSTAMP:{stamp:yyyyMMdd'T'HHmmss'Z'}",
            $"DTSTART:{start:yyyyMMdd'T'HHmmss'Z'}",
            $"DTEND:{end:yyyyMMdd'T'HHmmss'Z'}",
            $"SUMMARY:{Escape($"Entrevista · {candidate}")}",
            $"DESCRIPTION:{Escape($"Duración: {interview.DurationMin} minutos. Modalidad: {InterviewWords.ToDatabase(interview.Mode)}.")}",
        };

        if (!string.IsNullOrWhiteSpace(interview.Location))
        {
            lines.Add($"LOCATION:{Escape(interview.Location)}");
        }

        lines.Add("END:VEVENT");
        lines.Add("END:VCALENDAR");

        await transaction.CommitAsync(cancellationToken);

        return new CalendarFile(
            string.Join("\r\n", lines) + "\r\n",
            $"entrevista-{start:yyyyMMdd-HHmm}.ics");
    }

    private static Recommendation ParseRecommendation(string? value) => value switch
    {
        "hire" => Recommendation.Hire,
        "no_hire" => Recommendation.NoHire,
        "undecided" => Recommendation.Undecided,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The recommendation is hire, no_hire or undecided.",
            field: "recommendation"),
    };

    private static InterviewHistory History(
        Interview interview, InterviewChange action, string? reason, Guid actorId, DateTimeOffset at) =>
        new()
        {
            TenantId = interview.TenantId,
            InterviewId = interview.Id,
            Action = action,
            PreviousScheduledAt = interview.ScheduledAt,
            PreviousDurationMin = interview.DurationMin,
            PreviousMode = interview.Mode,
            PreviousLocation = interview.Location,
            Reason = reason,
            ChangedBy = actorId,
            ChangedAt = at,
        };

    private static InterviewMode? ParseMode(string? mode) => mode switch
    {
        null or "" => null,
        "in_person" => InterviewMode.InPerson,
        "phone" => InterviewMode.Phone,
        "video" => InterviewMode.Video,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed, "The mode is in_person, phone or video.", field: "mode"),
    };

    private async Task<IReadOnlyList<InterviewView>> BuildAsync(
        List<Interview> interviews, CancellationToken cancellationToken)
    {
        if (interviews.Count == 0)
        {
            return [];
        }

        var ids = interviews.Select(interview => interview.Id).ToList();

        var panels = await db.InterviewPanels.AsNoTracking()
            .Where(member => ids.Contains(member.InterviewId))
            .ToListAsync(cancellationToken);

        var feedbacks = await db.InterviewFeedbacks.AsNoTracking()
            .Where(feedback => ids.Contains(feedback.InterviewId))
            .OrderBy(feedback => feedback.SubmittedAt)
            .ToListAsync(cancellationToken);

        var userIds = panels.Select(member => member.UserId)
            .Concat(feedbacks.Select(feedback => feedback.InterviewerId))
            .Distinct()
            .ToList();

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        decimal? PanelScore(Guid interviewId)
        {
            var latest = feedbacks
                .Where(feedback => feedback.InterviewId == interviewId)
                .GroupBy(feedback => feedback.InterviewerId)
                .Select(group => group.OrderByDescending(feedback => feedback.Version).First())
                .Select(feedback => feedback.WeightedScore)
                .Where(score => score.HasValue)
                .Select(score => score!.Value)
                .ToList();

            return latest.Count == 0
                ? null
                : decimal.Round(latest.Average(), 2, MidpointRounding.AwayFromZero);
        }

        return interviews
            .Select(interview => new InterviewView(
                interview.Id,
                interview.ApplicationId,
                interview.StageName,
                interview.ScheduledAt,
                interview.DurationMin,
                InterviewWords.ToDatabase(interview.Mode),
                interview.Location,
                InterviewWords.ToDatabase(interview.Status),
                interview.Result == null
                    ? null
                    : interview.Result == InterviewResult.Passed ? "passed" : "failed",
                interview.CreatedBy,
                PanelScore(interview.Id),
                panels
                    .Where(member => member.InterviewId == interview.Id)
                    .Select(member => new InterviewPanelMember(
                        member.UserId, users.GetValueOrDefault(member.UserId, member.UserId.ToString("D"))))
                    .ToList(),
                feedbacks
                    .Where(feedback => feedback.InterviewId == interview.Id)
                    .Select(feedback => new FeedbackView(
                        feedback.Id,
                        feedback.InterviewerId,
                        users.GetValueOrDefault(feedback.InterviewerId, feedback.InterviewerId.ToString("D")),
                        feedback.Version,
                        feedback.Scores.ToJsonString(),
                        feedback.WeightedScore,
                        InterviewWords.ToDatabase(feedback.Recommendation),
                        feedback.Comment,
                        feedback.SubmittedAt))
                    .ToList()))
            .ToList();
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An interview lives inside a tenant; none is bound.");
}
