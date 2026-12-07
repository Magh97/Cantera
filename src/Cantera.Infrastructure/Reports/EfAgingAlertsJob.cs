using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Org.Calendar;
using Cantera.Application.Reports;
using Cantera.Domain.Audit;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Reports;

/// <summary>V2-099. One notice per stay: the alert is not repeated while the application is late.</summary>
public sealed class EfAgingAlertsJob(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock,
    IWorkingDays workingDays,
    INotifier notifier) : IAgingAlertsJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("The aging pass runs inside a tenant; none is bound.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var now = clock.UtcNow;

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Active)
            .ToDictionaryAsync(stage => stage.Id, cancellationToken);

        var active = await (
            from application in db.Applications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where application.Status == ApplicationStatus.Active
            select new
            {
                application.Id,
                application.CurrentStageId,
                application.CurrentSince,
                vacancy.RequestId,
                unit.OrganizationId,
            }).ToListAsync(cancellationToken);

        var requestIds = active.Select(row => row.RequestId).Distinct().ToList();

        var assignments = await db.RequestAssignments.AsNoTracking()
            .Where(row => row.Active && requestIds.Contains(row.RequestId))
            .OrderByDescending(row => row.AssignedAt)
            .ToListAsync(cancellationToken);

        var requestRecruiter = assignments
            .GroupBy(row => row.RequestId)
            .ToDictionary(group => group.Key, group => group.First().RecruiterUserId);

        var recruiterIds = requestRecruiter.Values.Distinct().ToList();

        var recruiters = await db.UserAccounts.AsNoTracking()
            .Where(user => recruiterIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Email, cancellationToken);

        var applicationIds = active.Select(row => row.Id).ToList();

        var alerted = await db.ProcessEvents.AsNoTracking()
            .Where(row => row.Entity == "application"
                && applicationIds.Contains(row.EntityId)
                && row.Action == "aging.alerted")
            .Select(row => new { row.EntityId, row.OccurredAt })
            .ToListAsync(cancellationToken);

        var alerts = new List<(Guid ApplicationId, string Email, Guid OrganizationId, DateTimeOffset Since)>();

        foreach (var application in active)
        {
            if (!stages.TryGetValue(application.CurrentStageId, out var stage))
            {
                continue;
            }

            var age = await workingDays.BetweenAsync(
                DateOnly.FromDateTime(application.CurrentSince.UtcDateTime),
                today,
                application.OrganizationId,
                cancellationToken);

            if (age <= stage.SlaDays)
            {
                continue;
            }

            if (!requestRecruiter.TryGetValue(application.RequestId, out var recruiter)
                || !recruiters.TryGetValue(recruiter, out var email))
            {
                continue;
            }

            if (alerted.Any(row => row.EntityId == application.Id && row.OccurredAt >= application.CurrentSince))
            {
                continue;
            }

            alerts.Add((application.Id, email, application.OrganizationId ?? Guid.Empty, application.CurrentSince));
        }

        foreach (var alert in alerts)
        {
            db.ProcessEvents.Add(ProcessEvent.Create(
                tenantId,
                alert.OrganizationId == Guid.Empty ? null : alert.OrganizationId,
                "application",
                alert.ApplicationId,
                "aging.alerted",
                null,
                null,
                new { stageOverdue = true },
                Guid.Empty,
                now));
        }

        await db.SaveChangesAsync(cancellationToken);

        if (alerts.Count > 0)
        {
            await notifier.QueueAsync(
                alerts.Select(row => new RequestNotification(
                    NotificationKeys.AgingOverdue, row.Email, row.ApplicationId)).ToList(),
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return alerts.Count;
    }
}
