using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Publications;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Catalogs;

/// <summary>
/// Channels and publication templates, inside the tenant the guard bound. The sample text of a
/// view is rendered with empty values: it is the shape of what the template produces, not a
/// preview of a vacancy that does not exist yet.
/// </summary>
public sealed class EfPublicationDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IPublicationDirectory
{
    public async Task<IReadOnlyList<ChannelView>> ListChannelsAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var channels = await db.PublicationChannels
            .AsNoTracking()
            .OrderBy(channel => channel.Key)
            .Select(channel => new ChannelView(channel.Id, channel.Key, channel.Name, channel.IsBuiltin, channel.Active))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return channels;
    }

    public async Task<ChannelView?> FindChannelAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var channel = await db.PublicationChannels
            .AsNoTracking()
            .Where(candidate => candidate.Id == id)
            .Select(candidate => new ChannelView(candidate.Id, candidate.Key, candidate.Name, candidate.IsBuiltin, candidate.Active))
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return channel;
    }

    public async Task<PublicationChannel?> FindChannelEntityAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var channel = await db.PublicationChannels.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return channel;
    }

    public async Task<ChannelView> AddChannelAsync(PublicationChannel channel, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.PublicationChannels.Add(channel);
        await SaveAsync("name", cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ChannelView(channel.Id, channel.Key, channel.Name, channel.IsBuiltin, channel.Active);
    }

    public async Task<ChannelView> UpdateChannelAsync(PublicationChannel channel, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.PublicationChannels.Update(channel);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ChannelView(channel.Id, channel.Key, channel.Name, channel.IsBuiltin, channel.Active);
    }

    public async Task<IReadOnlyList<PublicationTemplateView>> ListTemplatesAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var templates = await db.PublicationTemplates.AsNoTracking().OrderBy(template => template.Name).ToListAsync(cancellationToken);
        var views = await ToViewsAsync(templates, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views;
    }

    public async Task<PublicationTemplateView?> FindTemplateAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var template = await db.PublicationTemplates.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        var view = template is null ? null : (await ToViewsAsync([template], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<PublicationTemplate?> FindTemplateEntityAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var template = await db.PublicationTemplates.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return template;
    }

    public async Task<PublicationTemplateView> AddTemplateAsync(PublicationTemplate draft, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.PublicationTemplates.Add(draft);
        await db.SaveChangesAsync(cancellationToken);

        var view = (await ToViewsAsync([draft], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<PublicationTemplateView> UpdateTemplateAsync(PublicationTemplate changed, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.PublicationTemplates.Update(changed);
        await db.SaveChangesAsync(cancellationToken);

        var view = (await ToViewsAsync([changed], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    private async Task SaveAsync(string field, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That channel key already exists in this tenant.",
                field);
        }
    }

    private async Task<List<PublicationTemplateView>> ToViewsAsync(List<PublicationTemplate> templates, CancellationToken cancellationToken)
    {
        var channelIds = templates.Select(template => template.ChannelId).Distinct().ToList();

        var keys = await db.PublicationChannels
            .AsNoTracking()
            .Where(channel => channelIds.Contains(channel.Id))
            .ToDictionaryAsync(channel => channel.Id, channel => channel.Key, cancellationToken);

        return templates.Select(template => new PublicationTemplateView(
            template.Id,
            template.ChannelId,
            keys.GetValueOrDefault(template.ChannelId, string.Empty),
            template.Name,
            template.TitlePattern,
            template.BodyTemplate,
            template.CharacterLimit,
            template.RequiredFields,
            template.Active,
            $"{template.TitlePattern}\n{template.BodyTemplate}".Trim()))
            .ToList();
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A publication query runs inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}

