using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;

namespace Cantera.Application.Vacancies;

public sealed record PublicationView(
    Guid Id,
    Guid VacancyId,
    Guid ChannelId,
    string ChannelName,
    DateTimeOffset PublishedAt,
    string? Url,
    string Status,
    decimal Cost,
    string Title,
    string Body,
    int Length);

public sealed record RecordPublicationCommand(
    Guid VacancyId,
    Guid ChannelId,
    string? Url,
    decimal? Cost,
    string? Status);

public interface IPublicationLog
{
    Task<VacancyChannelView?> FindChannelAsync(Guid vacancyId, Guid channelId, CancellationToken cancellationToken);

    Task<PublicationView> AddAsync(
        PublicationRecord record,
        VacancyChannelView channel,
        PublicationRender render,
        CancellationToken cancellationToken);
}

/// <summary>
/// TPL-09 and JOB-04. The render happens here, before anything is written: a template with a
/// placeholder this vacancy cannot fill is refused with the placeholder named, and nothing is stored,
/// because the contract promises that no partial text is saved. A published record needs the address
/// where it can be read — the table refuses it too, and the use case says which field is missing
/// before the database has to.
/// </summary>
public sealed class RecordPublicationHandler(
    IVacancyDirectory vacancies,
    IPublicationDirectory publications,
    IPublicationLog log,
    ITenantSettings settings,
    IClock clock)
{
    public async Task<PublicationView> HandleAsync(
        Guid actorId, RecordPublicationCommand command, CancellationToken cancellationToken)
    {
        var vacancy = await vacancies.FindAsync(command.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.", field: "vacancyId");

        var channel = await log.FindChannelAsync(command.VacancyId, command.ChannelId, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That channel is not selected for this vacancy. Select it before recording a publication.",
                field: "channelId");

        var template = await publications.FindTemplateAsync(channel.PublicationTemplateId, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.NotFound,
                "The publication template of that channel does not exist.",
                field: "channelId");

        var tenant = await settings.ReadAsync(cancellationToken);
        var render = PublicationText.Render(
            template.TitlePattern,
            template.BodyTemplate,
            template.CharacterLimit,
            vacancy.TemplateSnapshot,
            tenant.Currency);

        var status = ParseStatus(command.Status);
        var url = string.IsNullOrWhiteSpace(command.Url) ? null : command.Url.Trim();

        if (status == PublicationStatus.Published && url is null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A published record needs the address where it can be read.",
                field: "url");
        }

        var record = new PublicationRecord
        {
            TenantId = vacancy.TenantId,
            VacancyChannelId = channel.Id,
            PublishedAt = clock.UtcNow,
            Url = url,
            Status = status,
            Cost = command.Cost ?? 0m,
            RecordedBy = actorId,
        };

        return await log.AddAsync(record, channel, render, cancellationToken);
    }

    private static PublicationStatus ParseStatus(string? status) =>
        (status ?? "published").Trim().ToLowerInvariant() switch
        {
            "published" => PublicationStatus.Published,
            "paused" => PublicationStatus.Paused,
            "closed" => PublicationStatus.Closed,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status is 'published', 'paused' or 'closed'.",
                field: "status"),
        };
}
