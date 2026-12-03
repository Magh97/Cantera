using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Publications;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;

namespace Cantera.Application.Vacancies;

public sealed record VacancyChannelView(
    Guid Id,
    Guid VacancyId,
    Guid ChannelId,
    string ChannelKey,
    string ChannelName,
    Guid PublicationTemplateId,
    string PublicationTemplateName)
{
    public static VacancyChannelView From(VacancyChannel channel, ChannelView source, PublicationTemplateView renderedBy) =>
        new(
            channel.Id,
            channel.VacancyId,
            channel.ChannelId,
            source.Key,
            source.Name,
            channel.PublicationTemplateId,
            renderedBy.Name);
}

public sealed record SelectChannelCommand(Guid VacancyId, Guid ChannelId, Guid PublicationTemplateId);

/// <summary>
/// JOB-03. A channel is chosen with the template that renders its text, and it is chosen once: a
/// vacancy announced twice on LinkedIn is two records of the same announcement and a source report
/// that counts it twice. Adding it again is a validation failure and not a state conflict, because
/// nothing about the vacancy changed — the request asks for something already true.
/// </summary>
public sealed class SelectChannelHandler(
    IVacancyDirectory vacancies,
    IPublicationDirectory publications,
    ICurrentTenant currentTenant)
{
    public async Task<VacancyChannelView> HandleAsync(
        SelectChannelCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A channel is selected inside a tenant; none is bound.");

        if (await vacancies.FindAsync(command.VacancyId, cancellationToken) is null)
        {
            throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.", field: "vacancyId");
        }

        var channel = await publications.FindChannelAsync(command.ChannelId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The channel does not exist.", field: "channelId");

        if (!channel.Active)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The channel is retired; a vacancy is announced on an active one.",
                field: "channelId");
        }

        var template = await publications.FindTemplateAsync(command.PublicationTemplateId, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.NotFound,
                "The publication template does not exist.",
                field: "publicationTemplateId");

        if (!template.Active)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The publication template is retired.",
                field: "publicationTemplateId");
        }

        if (template.ChannelId != channel.Id)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The publication template belongs to another channel; the text is written for a character limit that channel does not have.",
                field: "publicationTemplateId");
        }

        if (await vacancies.HasChannelAsync(command.VacancyId, command.ChannelId, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That channel is already selected for this vacancy. Edit its template instead of adding it again.",
                field: "channelId");
        }

        var selection = new VacancyChannel
        {
            TenantId = tenantId,
            VacancyId = command.VacancyId,
            ChannelId = channel.Id,
            PublicationTemplateId = template.Id,
        };

        return await vacancies.AddChannelAsync(selection, channel, template, cancellationToken);
    }
}
