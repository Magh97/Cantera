using Cantera.Application.Abstractions;
using Cantera.Application.Intakes;
using Cantera.Application.Notifications;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Intakes;

/// <summary>
/// CVS-03. Turns a written blob into a receipt. The file is looked up by hash inside the tenant
/// first: if the bytes are already here the receipt points at the existing file and is marked
/// <c>duplicate</c>, which is what lets a queue explain why a CV arrived twice without storing it
/// twice.
/// </summary>
public sealed class EfIntakeDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    INotifier notifier) : IIntakeDirectory
{
    public async Task<IReadOnlyList<IntakeQueueItem>> ListQueueAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var rows = await (
            from intake in db.Intakes.AsNoTracking()
            join file in db.StoredFiles.AsNoTracking() on intake.FileId equals file.Id
            where intake.CandidateId == null && intake.Status != IntakeStatus.Rejected
            orderby intake.ReceivedAt
            select new { Intake = intake, File = file }).ToListAsync(cancellationToken);

        var vacancyIds = rows
            .Where(row => row.Intake.VacancyId is not null)
            .Select(row => row.Intake.VacancyId!.Value)
            .Distinct()
            .ToList();

        var vacancies = await db.Vacancies.AsNoTracking()
            .Where(vacancy => vacancyIds.Contains(vacancy.Id))
            .ToListAsync(cancellationToken);

        var titles = vacancies.ToDictionary(vacancy => vacancy.Id, vacancy => vacancy.TemplateSnapshot.Name);

        var queue = rows
            .Select(row => new IntakeQueueItem(
                row.Intake.Id,
                WordOf(row.Intake.Status),
                row.Intake.FromAddress,
                row.Intake.Subject,
                row.Intake.ReceivedAt,
                row.File.OriginalName,
                row.File.SizeBytes,
                row.File.Mime,
                row.File.Id,
                row.Intake.VacancyId,
                row.Intake.VacancyId is { } vacancyId ? titles.GetValueOrDefault(vacancyId) : null,
                row.Intake.SourceChannelId))
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return queue;
    }

    public async Task<bool> HasMessageAsync(string messageId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var seen = await db.Intakes.AnyAsync(intake => intake.MessageId == messageId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return seen;
    }

    public async Task<IntakeView> RecordAsync(
        StoredBlob blob,
        string fromAddress,
        string? subject,
        DateTimeOffset receivedAt,
        Guid? uploadedBy,
        string? messageId,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var existingFileId = await db.StoredFiles
            .Where(file => file.Sha256 == blob.Sha256)
            .Select(file => (Guid?)file.Id)
            .SingleOrDefaultAsync(cancellationToken);

        var duplicate = existingFileId is not null;

        Guid fileId;
        if (existingFileId is { } known)
        {
            fileId = known;
        }
        else
        {
            var file = new StoredFile
            {
                TenantId = tenantId,
                StorageKey = blob.StorageKey,
                Sha256 = blob.Sha256,
                SizeBytes = blob.SizeBytes,
                Mime = blob.Mime,
                OriginalName = blob.OriginalName,
                UploadedBy = uploadedBy,
            };

            db.StoredFiles.Add(file);
            fileId = file.Id;
        }

        var intake = new Intake
        {
            TenantId = tenantId,
            MessageId = messageId,
            FromAddress = fromAddress,
            Subject = subject,
            ReceivedAt = receivedAt,
            FileId = fileId,
            Status = duplicate ? IntakeStatus.Duplicate : IntakeStatus.Unrouted,
        };

        db.Intakes.Add(intake);
        await db.SaveChangesAsync(cancellationToken);

        await notifier.QueueAsync(
            [new RequestNotification(NotificationKeys.IntakeReceived, fromAddress, intake.Id)],
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new IntakeView(
            intake.Id,
            WordOf(intake.Status),
            fileId,
            blob.Sha256,
            blob.OriginalName,
            blob.SizeBytes,
            blob.Mime,
            fromAddress,
            subject,
            receivedAt,
            intake.VacancyId,
            intake.SourceChannelId);
    }

    public async Task<IntakeView> RouteAsync(
        Guid intakeId, Guid vacancyId, Guid channelId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var intake = await db.Intakes.SingleOrDefaultAsync(candidate => candidate.Id == intakeId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The intake does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == vacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.", field: "vacancyId");

        // FLOWS.md F3: a paused or closed vacancy refuses the route and the intake stays unrouted.
        if (vacancy.Status != VacancyStatus.Open)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                "The vacancy is not open for applications.",
                field: "vacancyId");
        }

        var published = await db.VacancyChannels
            .AnyAsync(link => link.VacancyId == vacancyId && link.ChannelId == channelId, cancellationToken);

        if (!published)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The channel is not selected for this vacancy.",
                field: "channelId");
        }

        intake.Route(vacancyId, channelId);
        await db.SaveChangesAsync(cancellationToken);

        var view = await ViewAsync(intake, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<IntakeView> RejectAsync(Guid intakeId, string reason, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var intake = await db.Intakes.SingleOrDefaultAsync(candidate => candidate.Id == intakeId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The intake does not exist.");

        intake.Reject(reason);
        await db.SaveChangesAsync(cancellationToken);

        var view = await ViewAsync(intake, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    private async Task<IntakeView> ViewAsync(Intake intake, CancellationToken cancellationToken)
    {
        var file = await db.StoredFiles.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == intake.FileId, cancellationToken);

        return new IntakeView(
            intake.Id,
            WordOf(intake.Status),
            intake.FileId,
            file.Sha256,
            file.OriginalName,
            file.SizeBytes,
            file.Mime,
            intake.FromAddress,
            intake.Subject,
            intake.ReceivedAt,
            intake.VacancyId,
            intake.SourceChannelId);
    }

    private static string WordOf(IntakeStatus status) => status switch
    {
        IntakeStatus.Unrouted => "unrouted",
        IntakeStatus.Routed => "routed",
        IntakeStatus.Rejected => "rejected",
        _ => "duplicate",
    };
}
