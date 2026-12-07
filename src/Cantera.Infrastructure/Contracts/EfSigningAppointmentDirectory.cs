using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Application.Notifications;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Contracts;

/// <summary>
/// V2-071. The signing appointment of an application. The move writes the new row and supersedes the
/// previous one in the same transaction, so the history cannot claim a change that did not happen.
/// </summary>
public sealed class EfSigningAppointmentDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    INotifier notifier,
    IClock clock) : ISigningAppointmentDirectory
{
    public async Task<IReadOnlyList<SigningAppointmentView>> ListForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.SigningAppointments.AsNoTracking()
            .Where(appointment => appointment.ApplicationId == applicationId)
            .OrderByDescending(appointment => appointment.CreatedAt)
            .ThenByDescending(appointment => appointment.Id)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows.Select(ToView).ToList();
    }

    public async Task<SigningAppointmentView> ScheduleAsync(
        Guid applicationId,
        DateTimeOffset scheduledAt,
        short durationMin,
        string? mode,
        string? place,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var exists = await db.Applications.AsNoTracking()
            .AnyAsync(application => application.Id == applicationId, cancellationToken);

        if (!exists)
        {
            throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");
        }

        var appointment = new SigningAppointment
        {
            TenantId = TenantId(),
            ApplicationId = applicationId,
            ScheduledAt = scheduledAt,
            DurationMin = durationMin,
            Mode = SigningAppointmentHandlers.ParseMode(mode),
            Place = string.IsNullOrWhiteSpace(place) ? null : place.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.SigningAppointments.Add(appointment);
        await SaveAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "signing_appointment",
            entityId: appointment.Id,
            action: "schedule",
            before: null,
            after: new { applicationId, scheduledAt },
            reason: null,
            cancellationToken);

        await NotifyAsync(applicationId, NotificationKeys.SigningScheduled, appointment.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(appointment);
    }

    public async Task<SigningAppointmentView> RescheduleAsync(
        Guid appointmentId,
        DateTimeOffset scheduledAt,
        short durationMin,
        string? mode,
        string? place,
        string? reason,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var current = await db.SigningAppointments
            .SingleOrDefaultAsync(appointment => appointment.Id == appointmentId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The signing appointment does not exist.");

        current.Supersede(reason, now);
        await db.SaveChangesAsync(cancellationToken);

        var next = new SigningAppointment
        {
            TenantId = TenantId(),
            ApplicationId = current.ApplicationId,
            ScheduledAt = scheduledAt,
            DurationMin = durationMin,
            Mode = SigningAppointmentHandlers.ParseMode(mode),
            Place = string.IsNullOrWhiteSpace(place) ? null : place.Trim(),
            ChangeReason = current.ChangeReason,
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.SigningAppointments.Add(next);
        await SaveAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "signing_appointment",
            entityId: next.Id,
            action: "reschedule",
            before: new { scheduledAt = current.ScheduledAt },
            after: new { scheduledAt = next.ScheduledAt },
            reason: current.ChangeReason,
            cancellationToken);

        await NotifyAsync(current.ApplicationId, NotificationKeys.SigningRescheduled, next.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(next);
    }

    public async Task<SigningAppointmentView> CancelAsync(
        Guid appointmentId, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var appointment = await db.SigningAppointments
            .SingleOrDefaultAsync(row => row.Id == appointmentId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The signing appointment does not exist.");

        appointment.Cancel(reason, clock.UtcNow);
        await SaveAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "signing_appointment",
            entityId: appointment.Id,
            action: "cancel",
            before: new { status = "scheduled" },
            after: new { status = "cancelled" },
            reason: appointment.CancelReason,
            cancellationToken);

        await NotifyAsync(appointment.ApplicationId, NotificationKeys.SigningCancelled, appointment.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(appointment);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure)
            when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The application already has a scheduled signing appointment.",
                field: "applicationId");
        }
    }

    private static SigningAppointmentView ToView(SigningAppointment appointment) => new(
        appointment.Id,
        appointment.ApplicationId,
        appointment.ScheduledAt,
        appointment.DurationMin,
        SigningAppointment.WordOf(appointment.Mode),
        appointment.Place,
        SigningAppointment.WordOf(appointment.Status),
        appointment.CancelReason ?? appointment.ChangeReason,
        appointment.CreatedAt);

    private async Task NotifyAsync(
        Guid applicationId, string template, Guid appointmentId, CancellationToken cancellationToken)
    {
        var email = await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            where application.Id == applicationId
            select candidate.Email).SingleOrDefaultAsync(cancellationToken);

        await notifier.QueueAsync(
            [new RequestNotification(template, email ?? string.Empty, appointmentId)],
            cancellationToken);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A signing appointment lives inside a tenant; none is bound.");
}
