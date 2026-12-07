using Cantera.Domain.Common;

namespace Cantera.Domain.Clients;

public enum ClientSubmissionStatus
{
    Sent,
    Accepted,
    Rejected,
    Withdrawn,
}

/// <summary>
/// V2-111. One candidate proposal from the agency to a client organization. One active submission
/// per client and application; the client accepts or rejects with a reason, the agency withdraws it.
/// </summary>
public sealed class ClientSubmission
{
    public const int MinimumReasonLength = 10;

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public Guid OrganizationId { get; set; }

    public ClientSubmissionStatus Status { get; set; } = ClientSubmissionStatus.Sent;

    public Guid SentBy { get; set; }

    public DateTimeOffset SentAt { get; set; }

    public Guid? RespondedBy { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public void Accept(Guid actorId, DateTimeOffset now)
    {
        Ensure(ClientSubmissionStatus.Sent, "Only a sent submission is accepted.");
        Status = ClientSubmissionStatus.Accepted;
        RespondedBy = actorId;
        RespondedAt = now;
        UpdatedAt = now;
    }

    public void Reject(Guid actorId, string? reason, DateTimeOffset now)
    {
        Ensure(ClientSubmissionStatus.Sent, "Only a sent submission is rejected.");
        Reason = Require(reason);
        Status = ClientSubmissionStatus.Rejected;
        RespondedBy = actorId;
        RespondedAt = now;
        UpdatedAt = now;
    }

    public void Withdraw(Guid actorId, string? reason, DateTimeOffset now)
    {
        Ensure(ClientSubmissionStatus.Sent, "Only a sent submission is withdrawn.");

        if (!string.IsNullOrWhiteSpace(reason))
        {
            Reason = reason.Trim();
        }

        Status = ClientSubmissionStatus.Withdrawn;
        RespondedBy = actorId;
        RespondedAt = now;
        UpdatedAt = now;
    }

    public static string WordOf(ClientSubmissionStatus status) => status switch
    {
        ClientSubmissionStatus.Accepted => "accepted",
        ClientSubmissionStatus.Rejected => "rejected",
        ClientSubmissionStatus.Withdrawn => "withdrawn",
        _ => "sent",
    };

    public static ClientSubmissionStatus StatusFrom(string word) => word switch
    {
        "accepted" => ClientSubmissionStatus.Accepted,
        "rejected" => ClientSubmissionStatus.Rejected,
        "withdrawn" => ClientSubmissionStatus.Withdrawn,
        _ => ClientSubmissionStatus.Sent,
    };

    private void Ensure(ClientSubmissionStatus expected, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(ErrorCodes.Conflict, message, field: "status");
        }
    }

    private static string Require(string? reason)
    {
        var trimmed = (reason ?? string.Empty).Trim();

        if (trimmed.Length < MinimumReasonLength)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                $"A rejection needs a reason of at least {MinimumReasonLength} characters.",
                field: "reason");
        }

        return trimmed;
    }
}
