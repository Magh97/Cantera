using Cantera.Domain.Common;

namespace Cantera.Domain.Contracts;

public enum SigningStatus
{
    Scheduled,
    Completed,
    Cancelled,
    Superseded,
}

public enum SigningMode
{
    InPerson,
    Phone,
    Video,
}

/// <summary>
/// V2-071. The appointment where the candidate signs the contract. One scheduled appointment per
/// application; rescheduling supersedes the current one and keeps it as history, and cancelling asks
/// for a reason. The contract of V2-073 is registered from a completed appointment.
/// </summary>
public sealed class SigningAppointment
{
    public const int MinimumReasonLength = 10;

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public DateTimeOffset ScheduledAt { get; set; }

    public short DurationMin { get; set; } = 30;

    public SigningMode Mode { get; set; } = SigningMode.InPerson;

    public string? Place { get; set; }

    public SigningStatus Status { get; set; } = SigningStatus.Scheduled;

    /// <summary>The reason of the change that produced this row, when it came from a reschedule.</summary>
    public string? ChangeReason { get; set; }

    public string? CancelReason { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public void Cancel(string? reason, DateTimeOffset now)
    {
        Ensure(SigningStatus.Scheduled, "Only a scheduled appointment is cancelled.");

        CancelReason = Require(reason, "reason");
        Status = SigningStatus.Cancelled;
        UpdatedAt = now;
    }

    public void Supersede(string? reason, DateTimeOffset now)
    {
        Ensure(SigningStatus.Scheduled, "Only a scheduled appointment is superseded.");
        ChangeReason = Require(reason, "reason");
        Status = SigningStatus.Superseded;
        UpdatedAt = now;
    }

    public void Complete(DateTimeOffset now)
    {
        Ensure(SigningStatus.Scheduled, "Only a scheduled appointment is completed.");
        Status = SigningStatus.Completed;
        UpdatedAt = now;
    }

    public static string WordOf(SigningStatus status) => status switch
    {
        SigningStatus.Completed => "completed",
        SigningStatus.Cancelled => "cancelled",
        SigningStatus.Superseded => "superseded",
        _ => "scheduled",
    };

    public static SigningStatus StatusFrom(string word) => word switch
    {
        "completed" => SigningStatus.Completed,
        "cancelled" => SigningStatus.Cancelled,
        "superseded" => SigningStatus.Superseded,
        _ => SigningStatus.Scheduled,
    };

    public static string WordOf(SigningMode mode) => mode switch
    {
        SigningMode.Phone => "phone",
        SigningMode.Video => "video",
        _ => "in_person",
    };

    public static SigningMode ModeFrom(string word) => word switch
    {
        "phone" => SigningMode.Phone,
        "video" => SigningMode.Video,
        _ => SigningMode.InPerson,
    };

    private void Ensure(SigningStatus expected, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(ErrorCodes.Conflict, message, field: "status");
        }
    }

    private static string Require(string? value, string field)
    {
        var trimmed = (value ?? string.Empty).Trim();

        if (trimmed.Length < MinimumReasonLength)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                $"The appointment change needs a reason of at least {MinimumReasonLength} characters.",
                field);
        }

        return trimmed;
    }
}
