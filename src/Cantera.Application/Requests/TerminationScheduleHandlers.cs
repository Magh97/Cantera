using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;

namespace Cantera.Application.Requests;

/// <summary>V2-078 and V2-079. The state of a departure after a cancel or a move.</summary>
public sealed record TerminationScheduleView(
    Guid RequestId,
    Guid EmployeeId,
    DateOnly? Date,
    string RequestStatus,
    string EmployeeStatus);

public interface ITerminationScheduleDirectory
{
    Task<TerminationScheduleView> CancelAsync(
        Guid requestId, string? reason, Guid actorId, CancellationToken cancellationToken);

    Task<TerminationScheduleView> RescheduleAsync(
        Guid requestId, DateOnly newDate, string? reason, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>
/// V2-078 and V2-079. A departure approved for a future day can still be withdrawn or moved, with
/// its reason of ten characters; the day it takes effect it is a fact and no longer changes.
/// </summary>
public sealed class TerminationScheduleHandlers(ITerminationScheduleDirectory schedule, IClock clock)
{
    public Task<TerminationScheduleView> CancelAsync(
        Guid requestId, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        EnsureReason(reason);
        return schedule.CancelAsync(requestId, reason, actorId, cancellationToken);
    }

    public Task<TerminationScheduleView> RescheduleAsync(
        Guid requestId, DateOnly date, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        EnsureReason(reason);

        if (date <= DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The new termination date must be in the future.",
                field: "date");
        }

        return schedule.RescheduleAsync(requestId, date, reason, actorId, cancellationToken);
    }

    private static void EnsureReason(string? reason)
    {
        if ((reason ?? string.Empty).Trim().Length < 10)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                "The change needs a reason of at least 10 characters.",
                field: "reason");
        }
    }
}
