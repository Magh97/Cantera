using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Vacancies;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Vacancies;

/// <summary>
/// Vacancies, inside the tenant the guard bound. The unique index on the request is the authority
/// for "one request, one vacancy", and the one on (vacancy, channel) for "one selection per channel";
/// this adapter turns their refusals into the codes the contract declares, so two simultaneous calls
/// cannot both win.
/// </summary>
public sealed class EfVacancyDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    Application.Tenancy.ITenantSettings settings) : IVacancyDirectory, IPublicationLog
{
    public async Task<Vacancy?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var vacancy = await db.Vacancies
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return vacancy;
    }

    public async Task<Vacancy?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var vacancy = await db.Vacancies
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.RequestId == requestId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return vacancy;
    }

    public async Task<bool> HasChannelAsync(Guid vacancyId, Guid channelId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var found = await db.VacancyChannels
            .AsNoTracking()
            .AnyAsync(
                channel => channel.VacancyId == vacancyId && channel.ChannelId == channelId,
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return found;
    }

    public async Task<VacancyView> AddAsync(Vacancy vacancy, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        vacancy.Folio = await NextFolioAsync(cancellationToken);
        db.Vacancies.Add(vacancy);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.RequestAlreadyConverted,
                "This request already became a vacancy.",
                field: "requestId");
        }

        await transaction.CommitAsync(cancellationToken);
        return VacancyView.From(vacancy);
    }

    /// <summary>The database allocates VAC-YYYY-NNNNNNNN with the same counter as the request folios.</summary>
    private async Task<string> NextFolioAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A vacancy lives inside a tenant; none is bound.");

        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "select next_vacancy_folio(@tenant, @year)";
        command.Parameters.Add(new NpgsqlParameter("tenant", tenantId));
        command.Parameters.Add(new NpgsqlParameter("year", DateTimeOffset.UtcNow.Year));

        return (string)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task<VacancyChannelView> AddChannelAsync(
        VacancyChannel channel,
        ChannelView source,
        PublicationTemplateView renderedBy,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.VacancyChannels.Add(channel);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That channel is already selected for this vacancy.",
                field: "channelId");
        }

        await transaction.CommitAsync(cancellationToken);
        return VacancyChannelView.From(channel, source, renderedBy);
    }

    public async Task<VacancyChannelView?> FindChannelAsync(
        Guid vacancyId, Guid channelId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var selection = await db.VacancyChannels
            .AsNoTracking()
            .Where(channel => channel.VacancyId == vacancyId && channel.ChannelId == channelId)
            .Join(db.PublicationChannels, channel => channel.ChannelId, source => source.Id, (channel, source) => new { channel, source })
            .Join(
                db.PublicationTemplates,
                pair => pair.channel.PublicationTemplateId,
                template => template.Id,
                (pair, template) => new { pair.channel, pair.source, template })
            .Select(pair => new VacancyChannelView(
                pair.channel.Id,
                pair.channel.VacancyId,
                pair.channel.ChannelId,
                pair.source.Key,
                pair.source.Name,
                pair.channel.PublicationTemplateId,
                pair.template.Name))
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return selection;
    }

    /// <summary>
    /// AUD-01: a publication record is a critical action, and the audit entry joins the insert.
    /// </summary>
    public async Task<PublicationView> AddAsync(
        PublicationRecord record,
        VacancyChannelView channel,
        PublicationRender render,
        CancellationToken cancellationToken)
    {        await using var transaction = await BeginAsync(cancellationToken);

        db.PublicationRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "publication_record",
            entityId: record.Id,
            action: "publish",
            before: null,
            after: new
            {
                channel = channel.ChannelName,
                url = record.Url,
                status = record.Status == PublicationStatus.Published ? "published" : record.Status == PublicationStatus.Paused ? "paused" : "closed",
                cost = record.Cost,
                characters = render.Length,
            },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new PublicationView(
            record.Id,
            channel.VacancyId,
            channel.ChannelId,
            channel.ChannelName,
            record.PublishedAt,
            record.Url,
            record.Status == PublicationStatus.Published ? "published" : record.Status == PublicationStatus.Paused ? "paused" : "closed",
            record.Cost,
            render.Title,
            render.Body,
            render.Length);
    }

    public async Task<VacancyView> UpdateAsync(Vacancy vacancy, string action, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var before = await db.Vacancies
            .AsNoTracking()
            .Where(candidate => candidate.Id == vacancy.Id)
            .Select(candidate => new { candidate.Status, candidate.Openings, candidate.Visibility, candidate.ClosedReason })
            .SingleAsync(cancellationToken);

        db.Vacancies.Update(vacancy);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "vacancy",
            entityId: vacancy.Id,
            action,
            before: new
            {
                status = VacancyWord.Of(before.Status),
                openings = before.Openings,
                visibility = before.Visibility == VacancyVisibility.Internal ? "internal" : "external",
                reason = before.ClosedReason,
            },
            after: new
            {
                status = VacancyWord.Of(vacancy.Status),
                openings = vacancy.Openings,
                visibility = vacancy.Visibility == VacancyVisibility.Internal ? "internal" : "external",
                reason = vacancy.ClosedReason,
            },
            reason: vacancy.ClosedReason,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return VacancyView.From(vacancy);
    }

    public async Task<VacancyView> CloseFilledAsync(
        Vacancy vacancy, HeadcountRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var before = await db.Vacancies
            .AsNoTracking()
            .Where(candidate => candidate.Id == vacancy.Id)
            .Select(candidate => new { candidate.Status, candidate.Openings })
            .SingleAsync(cancellationToken);

        db.Vacancies.Update(vacancy);
        db.HeadcountRequests.Update(request);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "vacancy",
            entityId: vacancy.Id,
            action: "close",
            before: new { status = VacancyWord.Of(before.Status), openings = before.Openings },
            after: new { status = VacancyWord.Of(vacancy.Status), openings = vacancy.Openings },
            reason: vacancy.ClosedReason,
            cancellationToken);

        await audit.WriteAsync(
            entity: "headcount_request",
            entityId: request.Id,
            action: "fill",
            before: new { status = HeadcountRequest.WordOf(RequestStatus.Approved) },
            after: new { status = HeadcountRequest.WordOf(request.Status), vacancy = vacancy.Id },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return VacancyView.From(vacancy);
    }

    public Task<IReadOnlyList<VacancyListItem>> ListAsync(
        VacancyStatus? status, Guid? unitId, DateTimeOffset now, CancellationToken cancellationToken,
        Guid? cursor = null, int take = 200) =>
        ListVisibleAsync(status, unitId, organizations: null, now, cancellationToken, cursor, take);

    public async Task<IReadOnlyList<VacancyListItem>> ListVisibleAsync(
        VacancyStatus? status,
        Guid? unitId,
        IReadOnlySet<Guid>? organizations,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? cursor = null,
        int take = 200)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var query =
            from vacancy in db.Vacancies.AsNoTracking()
            join orgUnit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals orgUnit.Id
            select new { Vacancy = vacancy, orgUnit.OrganizationId };

        if (status is { } wanted)
        {
            query = query.Where(row => row.Vacancy.Status == wanted);
        }

        if (unitId is { } unit)
        {
            query = query.Where(row => row.Vacancy.UnitId == unit);
        }

        if (organizations is not null)
        {
            query = query.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        if (cursor is { } cursorId)
        {
            var key = await db.Vacancies.AsNoTracking()
                .Where(vacancy => vacancy.Id == cursorId)
                .Select(vacancy => new { vacancy.CreatedAt, vacancy.Id })
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.ValidationFailed, "The cursor is not a vacancy of this list.", "cursor");

            query = query.Where(row => EF.Functions.LessThan(
                new ValueTuple<DateTimeOffset, Guid>(row.Vacancy.CreatedAt, row.Vacancy.Id),
                new ValueTuple<DateTimeOffset, Guid>(key.CreatedAt, key.Id)));
        }

        var rows = await query
            .OrderByDescending(row => row.Vacancy.CreatedAt)
            .ThenByDescending(row => row.Vacancy.Id)
            .Take(take)
            .Select(row => row.Vacancy)
            .ToListAsync(cancellationToken);

        // One grouped read for the page, not one count per row: the list shows a total and the
        // stage split, and a page of 200 vacancies must not pay 200 round trips for them.
        var ids = rows.Select(vacancy => vacancy.Id).ToList();
        var stageRows = await (
                from application in db.Applications.AsNoTracking()
                join stage in db.PipelineStages.AsNoTracking() on application.CurrentStageId equals stage.Id
                where ids.Contains(application.VacancyId)
                group application by new { application.VacancyId, stage.Key, stage.Name, stage.Position }
                into grouped
                select new
                {
                    grouped.Key.VacancyId,
                    grouped.Key.Key,
                    grouped.Key.Name,
                    grouped.Key.Position,
                    Total = grouped.Count(),
                })
            .ToListAsync(cancellationToken);

        var stagesByVacancy = stageRows
            .GroupBy(row => row.VacancyId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<VacancyStageCount>)group
                    .OrderBy(row => row.Position)
                    .Select(row => new VacancyStageCount(row.Key, row.Name, row.Position, row.Total))
                    .ToList());

        var items = rows
            .Select(vacancy =>
            {
                var stages = stagesByVacancy.GetValueOrDefault(vacancy.Id) ?? [];

                return new VacancyListItem(
                    vacancy.Id,
                    vacancy.Folio,
                    vacancy.RequestId,
                    vacancy.PositionId,
                    vacancy.TemplateSnapshot.PositionTitle,
                    vacancy.TemplateSnapshot.UnitName,
                    VacancyView.StatusWord(vacancy.Status),
                    vacancy.Visibility == VacancyVisibility.Internal ? "internal" : "external",
                    vacancy.Openings,
                    vacancy.FilledCount,
                    stages.Sum(stage => stage.Count),
                    stages,
                    vacancy.TargetDate,
                    vacancy.CreatedAt,
                    vacancy.Status is VacancyStatus.Open or VacancyStatus.Paused
                        ? (int)(now - vacancy.CreatedAt).TotalDays
                        : null);
            })
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return items;
    }

    public async Task<VacancyDetail?> FindDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        // Read before this method's transaction: the settings store opens its own, and one context
        // cannot run two at once.
        var currency = (await settings.ReadAsync(cancellationToken)).Currency;

        await using var transaction = await BeginAsync(cancellationToken);

        var vacancy = await db.Vacancies.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (vacancy is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var selections = await db.VacancyChannels
            .AsNoTracking()
            .Where(channel => channel.VacancyId == id)
            .Join(db.PublicationChannels, channel => channel.ChannelId, source => source.Id, (channel, source) => new { channel, source })
            .Join(
                db.PublicationTemplates,
                pair => pair.channel.PublicationTemplateId,
                template => template.Id,
                (pair, template) => new { pair.channel, pair.source, template })
            .OrderBy(pair => pair.source.Name)
            .ToListAsync(cancellationToken);

        var selectionIds = selections.Select(pair => pair.channel.Id).ToList();

        var publications = await db.PublicationRecords
            .AsNoTracking()
            .Where(record => selectionIds.Contains(record.VacancyChannelId))
            .OrderByDescending(record => record.PublishedAt)
            .ToListAsync(cancellationToken);

        var channels = selections
            .Select(pair => new VacancyChannelDetail(
                pair.channel.Id,
                pair.channel.ChannelId,
                pair.source.Key,
                pair.source.Name,
                pair.channel.PublicationTemplateId,
                pair.template.Name,
                pair.template.TitlePattern,
                pair.template.BodyTemplate,
                pair.template.CharacterLimit,
                Render(pair.template.TitlePattern, pair.template.BodyTemplate, pair.template.CharacterLimit, vacancy, currency),
                publications
                    .Where(record => record.VacancyChannelId == pair.channel.Id)
                    .Select(record => new PublicationSummary(
                        record.Id,
                        record.PublishedAt,
                        record.Url,
                        record.Status == PublicationStatus.Published ? "published" : record.Status == PublicationStatus.Paused ? "paused" : "closed",
                        record.Cost))
                    .ToList()))
            .ToList();

        var detail = new VacancyDetail(
            VacancyView.From(vacancy),
            vacancy.TemplateSnapshot.PositionTitle,
            vacancy.TemplateSnapshot.UnitName,
            channels);

        await transaction.CommitAsync(cancellationToken);
        return detail;
    }

    /// <summary>
    /// Renders one channel and turns a refusal into data. A template with a placeholder the vacancy
    /// cannot fill is a channel that cannot publish, and the screen says which one and why.
    /// </summary>
    private static ChannelRender Render(
        string titlePattern, string bodyTemplate, int characterLimit, Vacancy vacancy, string currency)
    {
        try
        {
            var render = PublicationText.Render(titlePattern, bodyTemplate, characterLimit, vacancy.TemplateSnapshot, currency);

            return new ChannelRender(render.Title, render.Body, render.Length, characterLimit, null, null);
        }
        catch (DomainException refusal)
        {
            return new ChannelRender(null, null, null, characterLimit, refusal.Code, refusal.Message);
        }
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A vacancy is written inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}
