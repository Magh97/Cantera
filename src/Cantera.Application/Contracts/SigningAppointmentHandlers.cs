using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;

namespace Cantera.Application.Contracts;

/// <summary>V2-071. One signing appointment and the reason of the change that produced it.</summary>
public sealed record SigningAppointmentView(
    Guid Id,
    Guid ApplicationId,
    DateTimeOffset ScheduledAt,
    short DurationMin,
    string Mode,
    string? Place,
    string Status,
    string? Reason,
    DateTimeOffset CreatedAt);

public interface ISigningAppointmentDirectory
{
    Task<IReadOnlyList<SigningAppointmentView>> ListForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken);

    Task<SigningAppointmentView> ScheduleAsync(
        Guid applicationId,
        DateTimeOffset scheduledAt,
        short durationMin,
        string? mode,
        string? place,
        Guid actorId,
        CancellationToken cancellationToken);

    Task<SigningAppointmentView> RescheduleAsync(
        Guid appointmentId,
        DateTimeOffset scheduledAt,
        short durationMin,
        string? mode,
        string? place,
        string? reason,
        Guid actorId,
        CancellationToken cancellationToken);

    Task<SigningAppointmentView> CancelAsync(
        Guid appointmentId, string? reason, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>
/// V2-071. Scheduling, moving and cancelling the signing appointment. The rules are here so the API
/// and the contract gate share them: a future instant, a place when the meeting has one, and a
/// reason of ten characters when a change cancels or moves the appointment.
/// </summary>
public sealed class SigningAppointmentHandlers(
    ISigningAppointmentDirectory appointments, IClock clock)
{
    public Task<IReadOnlyList<SigningAppointmentView>> ListAsync(
        Guid applicationId, CancellationToken cancellationToken) =>
        appointments.ListForApplicationAsync(applicationId, cancellationToken);

    public Task<SigningAppointmentView> ScheduleAsync(
        Guid applicationId,
        DateTimeOffset scheduledAt,
        short durationMin,
        string? mode,
        string? place,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        EnsureFuture(scheduledAt);
        EnsureDuration(durationMin);
        var parsed = ParseMode(mode);
        EnsurePlace(parsed, place);

        return appointments.ScheduleAsync(
            applicationId, scheduledAt, durationMin, WordOf(parsed), place, actorId, cancellationToken);
    }

    public Task<SigningAppointmentView> RescheduleAsync(
        Guid appointmentId,
        DateTimeOffset scheduledAt,
        short durationMin,
        string? mode,
        string? place,
        string? reason,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        EnsureFuture(scheduledAt);
        EnsureDuration(durationMin);
        var parsed = ParseMode(mode);
        EnsurePlace(parsed, place);
        EnsureReason(reason);

        return appointments.RescheduleAsync(
            appointmentId, scheduledAt, durationMin, WordOf(parsed), place, reason, actorId, cancellationToken);
    }

    public Task<SigningAppointmentView> CancelAsync(
        Guid appointmentId, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        EnsureReason(reason);
        return appointments.CancelAsync(appointmentId, reason, actorId, cancellationToken);
    }

    private void EnsureFuture(DateTimeOffset scheduledAt)
    {
        if (scheduledAt <= clock.UtcNow)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The signing date must be in the future.", field: "scheduledAt");
        }
    }

    private static void EnsureDuration(short durationMin)
    {
        if (durationMin is < 15 or > 240)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The signing lasts 15 to 240 minutes.", field: "durationMin");
        }
    }

    private static void EnsurePlace(SigningMode mode, string? place)
    {
        if (mode is SigningMode.InPerson or SigningMode.Video && string.IsNullOrWhiteSpace(place))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                mode == SigningMode.InPerson
                    ? "An in-person signing needs a place."
                    : "A video signing needs a link.",
                field: "place");
        }
    }

    private static void EnsureReason(string? reason)
    {
        if ((reason ?? string.Empty).Trim().Length < SigningAppointment.MinimumReasonLength)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                $"The change needs a reason of at least {SigningAppointment.MinimumReasonLength} characters.",
                field: "reason");
        }
    }

    public static SigningMode ParseMode(string? value) => (value ?? "in_person").Trim().ToLowerInvariant() switch
    {
        "phone" => SigningMode.Phone,
        "video" => SigningMode.Video,
        "in_person" => SigningMode.InPerson,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed, "The signing mode is in_person, phone or video.", field: "mode"),
    };

    public static string WordOf(SigningMode mode) => SigningAppointment.WordOf(mode);
}
