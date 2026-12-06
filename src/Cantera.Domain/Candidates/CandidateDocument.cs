using Cantera.Domain.Common;

namespace Cantera.Domain.Candidates;

public enum CandidateDocumentStatus
{
    Pending,
    Approved,
    Rejected,
}

public static class CandidateDocumentWords
{
    public static string ToDatabase(CandidateDocumentStatus status) => status switch
    {
        CandidateDocumentStatus.Pending => "pending",
        CandidateDocumentStatus.Approved => "approved",
        _ => "rejected",
    };

    public static CandidateDocumentStatus FromDatabase(string value) => value switch
    {
        "approved" => CandidateDocumentStatus.Approved,
        "rejected" => CandidateDocumentStatus.Rejected,
        _ => CandidateDocumentStatus.Pending,
    };
}

/// <summary>
/// V2-017. One version of one document of the candidate record. Only one row per candidate and type
/// is current; a new upload supersedes the previous one and keeps the history. RH approves or
/// rejects the current row with a reason, and a rejected or missing required type blocks the
/// contract.
/// </summary>
public sealed class CandidateDocument
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    public Guid DocumentTypeId { get; set; }

    public Guid FileId { get; set; }

    public short Version { get; set; }

    public CandidateDocumentStatus Status { get; set; } = CandidateDocumentStatus.Pending;

    public string? ReviewReason { get; set; }

    public Guid? ReviewedBy { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public bool Current { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public static CandidateDocument Create(
        Guid tenantId,
        Guid candidateId,
        Guid documentTypeId,
        Guid fileId,
        short version,
        DateTimeOffset now) =>
        new()
        {
            TenantId = tenantId,
            CandidateId = candidateId,
            DocumentTypeId = documentTypeId,
            FileId = fileId,
            Version = version,
            Status = CandidateDocumentStatus.Pending,
            Current = true,
            CreatedAt = now,
        };

    public void Approve(Guid reviewerId, DateTimeOffset now)
    {
        if (Status == CandidateDocumentStatus.Approved)
        {
            return;
        }

        Status = CandidateDocumentStatus.Approved;
        ReviewReason = null;
        ReviewedBy = reviewerId;
        ReviewedAt = now;
    }

    public void Reject(Guid reviewerId, string reason, DateTimeOffset now)
    {
        var trimmed = (reason ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Rejecting a document needs a reason.",
                field: "reason");
        }

        Status = CandidateDocumentStatus.Rejected;
        ReviewReason = trimmed;
        ReviewedBy = reviewerId;
        ReviewedAt = now;
    }

    /// <summary>V2-018. The previous version stops being the current one but stays readable.</summary>
    public void Supersede()
    {
        Current = false;
    }
}
