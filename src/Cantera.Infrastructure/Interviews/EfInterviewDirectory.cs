using Cantera.Application.Abstractions;
using Cantera.Application.Interviews;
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
public sealed class EfInterviewDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IInterviewDirectory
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

        var views = await BuildAsync([interview], cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views[0];
    }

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

        var userIds = panels.Select(member => member.UserId).Distinct().ToList();
        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        return interviews
            .Select(interview => new InterviewView(
                interview.Id,
                interview.ApplicationId,
                interview.ScheduledAt,
                interview.DurationMin,
                InterviewWords.ToDatabase(interview.Mode),
                interview.Location,
                InterviewWords.ToDatabase(interview.Status),
                interview.CreatedBy,
                panels
                    .Where(member => member.InterviewId == interview.Id)
                    .Select(member => new InterviewPanelMember(
                        member.UserId, users.GetValueOrDefault(member.UserId, member.UserId.ToString("D"))))
                    .ToList()))
            .ToList();
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("An interview lives inside a tenant; none is bound.");
}
