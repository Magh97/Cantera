using Cantera.Domain.Common;

namespace Cantera.Domain.Candidates;

public enum FinalistStatus
{
    Proposed,
    Confirmed,
    Validated,
    Rejected,
    Contracted,
}

/// <summary>
/// V2-060. The last candidate of an application and the handshakes around it: the requester or the
/// client proposes and confirms, RH or the agency validates, and a rejection returns the application
/// to the previous stage with its reason. Contracted is written by the contract of 2.0.6.
/// </summary>
public sealed class Finalist
{
    public const int MinimumRejectionReasonLength = 10;

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public FinalistStatus Status { get; set; } = FinalistStatus.Proposed;

    public Guid ProposedBy { get; set; }

    public DateTimeOffset ProposedAt { get; set; }

    public Guid? ConfirmedBy { get; set; }

    public DateTimeOffset? ConfirmedAt { get; set; }

    public Guid? ValidatedBy { get; set; }

    public DateTimeOffset? ValidatedAt { get; set; }

    public Guid? RejectedBy { get; set; }

    public DateTimeOffset? RejectedAt { get; set; }

    public string? RejectionReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static string WordOf(FinalistStatus status) => status switch
    {
        FinalistStatus.Confirmed => "confirmed",
        FinalistStatus.Validated => "validated",
        FinalistStatus.Rejected => "rejected",
        FinalistStatus.Contracted => "contracted",
        _ => "proposed",
    };

    public static FinalistStatus StatusFrom(string word) => word switch
    {
        "confirmed" => FinalistStatus.Confirmed,
        "validated" => FinalistStatus.Validated,
        "rejected" => FinalistStatus.Rejected,
        "contracted" => FinalistStatus.Contracted,
        _ => FinalistStatus.Proposed,
    };

    public void Confirm(Guid actorId, DateTimeOffset now)
    {
        Ensure(FinalistStatus.Proposed, "Only a proposed finalist is confirmed.");
        Status = FinalistStatus.Confirmed;
        ConfirmedBy = actorId;
        ConfirmedAt = now;
        UpdatedAt = now;
    }

    public void Validate(Guid actorId, DateTimeOffset now)
    {
        Ensure(FinalistStatus.Confirmed, "Only a confirmed finalist is validated.");
        Status = FinalistStatus.Validated;
        ValidatedBy = actorId;
        ValidatedAt = now;
        UpdatedAt = now;
    }

    public void Reject(Guid actorId, string? reason, DateTimeOffset now)
    {
        if (Status is not (FinalistStatus.Proposed or FinalistStatus.Confirmed))
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                "Only a proposed or confirmed finalist is rejected.",
                field: "status");
        }

        var why = (reason ?? string.Empty).Trim();

        if (why.Length < MinimumRejectionReasonLength)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                $"A rejection needs a reason of at least {MinimumRejectionReasonLength} characters.",
                field: "reason");
        }

        Status = FinalistStatus.Rejected;
        RejectedBy = actorId;
        RejectedAt = now;
        RejectionReason = why;
        UpdatedAt = now;
    }

    private void Ensure(FinalistStatus expected, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(ErrorCodes.RequestStateInvalid, message, field: "status");
        }
    }
}
