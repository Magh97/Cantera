using Cantera.Application.Abstractions;
using Cantera.Application.Storage;
using Cantera.Domain.Common;

namespace Cantera.Application.Intakes;

/// <summary>What a receipt looks like to the client once it is stored.</summary>
public sealed record IntakeView(
    Guid Id,
    string Status,
    Guid FileId,
    string Sha256,
    string OriginalName,
    long SizeBytes,
    string Mime,
    string FromAddress,
    string? Subject,
    DateTimeOffset ReceivedAt,
    Guid? VacancyId,
    Guid? SourceChannelId);

/// <summary>CVS-07. One row of the queue: what arrived, from whom, and the file that came with it.</summary>
public sealed record IntakeQueueItem(
    Guid Id,
    string Status,
    string FromAddress,
    string? Subject,
    DateTimeOffset ReceivedAt,
    string FileName,
    long SizeBytes,
    string Mime,
    Guid FileId,
    Guid? VacancyId,
    string? VacancyTitle,
    Guid? SourceChannelId);

/// <summary>
/// CVS-02 and CVS-03. Persists one arrival after the bytes are written. The directory decides
/// duplicate by content, not by the caller: a stored file with the same hash already exists, so the
/// receipt reuses it and is marked <c>duplicate</c> instead of writing a second copy.
/// </summary>
public interface IIntakeDirectory
{
    Task<IReadOnlyList<IntakeQueueItem>> ListQueueAsync(CancellationToken cancellationToken);

    Task<bool> HasMessageAsync(string messageId, CancellationToken cancellationToken);

    Task<IntakeView> RecordAsync(
        StoredBlob blob,
        string fromAddress,
        string? subject,
        DateTimeOffset receivedAt,
        Guid? uploadedBy,
        string? messageId,
        CancellationToken cancellationToken);

    Task<IntakeView> RouteAsync(
        Guid intakeId, Guid vacancyId, Guid channelId, CancellationToken cancellationToken);

    Task<IntakeView> RejectAsync(Guid intakeId, string reason, CancellationToken cancellationToken);
}

/// <summary>
/// T-055, CVS-04 and JOB-07. Routing binds a receipt to a vacancy and to the channel it came
/// through, and the channel must be one the vacancy publishes on: the application created later
/// inherits it, and a source that was never published is not a source. Rejecting needs a reason
/// because a receipt removed without one is a CV nobody can explain.
/// </summary>
public sealed class IntakeRoutingHandlers(IIntakeDirectory intakes)
{
    public Task<IntakeView> RouteAsync(
        Guid intakeId, Guid vacancyId, Guid channelId, CancellationToken cancellationToken) =>
        intakes.RouteAsync(intakeId, vacancyId, channelId, cancellationToken);

    public Task<IntakeView> RejectAsync(Guid intakeId, string? reason, CancellationToken cancellationToken)
    {
        var trimmed = (reason ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                "Rejecting an intake needs a reason.",
                field: "reason");
        }

        return intakes.RejectAsync(intakeId, trimmed, cancellationToken);
    }
}

/// <summary>
/// T-053 and CVS-02. A recruiter uploads a CV by hand and the receipt is born unrouted, with the
/// uploader's work email as its origin. No message identifier: nobody sent a message, a person
/// chose a file. The storage adapter names it by its hash before the receipt exists, so a repeat
/// upload can be recognised as the same content.
/// </summary>
public sealed class UploadIntakeHandler(
    IIntakeDirectory intakes,
    IStorage storage,
    ICurrentTenant currentTenant,
    IAuditContext auditContext,
    IIdentityDirectory identity,
    IClock clock)
{
    public async Task<IntakeView> HandleAsync(
        Stream content,
        string? fileName,
        string? mime,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The upload needs a file name.", field: "file");
        }

        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An upload happens inside a tenant; none is bound.");

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("An upload has an actor; the endpoint is not guarded.");

        var actor = await identity.FindSessionUserAsync(actorId, tenantId, cancellationToken)
            ?? throw new InvalidOperationException("The signed-in account was not found in its tenant.");

        var blob = await storage.PutAsync(
            content,
            fileName,
            string.IsNullOrWhiteSpace(mime) ? "application/octet-stream" : mime,
            cancellationToken);

        return await intakes.RecordAsync(
            blob,
            actor.Email,
            subject: null,
            clock.UtcNow,
            uploadedBy: actorId,
            messageId: null,
            cancellationToken);
    }
}

/// <summary>
/// T-059 and CVS-07. The queue: receipts without a candidate, oldest first. A rejected receipt is
/// not waiting for anything, and a receipt that became a candidate has left the queue.
/// </summary>
public sealed class IntakeQueries(IIntakeDirectory intakes)
{
    public Task<IReadOnlyList<IntakeQueueItem>> ListAsync(CancellationToken cancellationToken) =>
        intakes.ListQueueAsync(cancellationToken);
}