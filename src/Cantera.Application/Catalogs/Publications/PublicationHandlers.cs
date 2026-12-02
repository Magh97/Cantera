using Cantera.Application.Abstractions;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;

namespace Cantera.Application.Catalogs.Publications;

public sealed record ChannelView(Guid Id, string Key, string Name, bool Builtin, bool Active);

public sealed record PublicationTemplateView(
    Guid Id,
    Guid ChannelId,
    string ChannelKey,
    string Name,
    string TitlePattern,
    string BodyTemplate,
    int CharacterLimit,
    IReadOnlyList<string> RequiredFields,
    bool Active,
    string RawText);

public sealed record ChannelDraft(string? Key, string? Name);

public sealed record PublicationTemplateDraft(
    Guid ChannelId,
    string? Name,
    string? TitlePattern,
    string? BodyTemplate,
    int CharacterLimit,
    IReadOnlyList<string>? RequiredFields,
    IReadOnlyDictionary<string, string>? SampleValues);

/// <summary>
/// The publication catalog. Views are built by the store because a template is only meaningful
/// next to its channel's key, and the join belongs where the rows are.
/// </summary>
public interface IPublicationDirectory
{
    Task<IReadOnlyList<ChannelView>> ListChannelsAsync(CancellationToken cancellationToken);

    Task<ChannelView?> FindChannelAsync(Guid id, CancellationToken cancellationToken);

    Task<ChannelView> AddChannelAsync(PublicationChannel channel, CancellationToken cancellationToken);

    Task<ChannelView> UpdateChannelAsync(PublicationChannel channel, CancellationToken cancellationToken);

    Task<PublicationChannel?> FindChannelEntityAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<PublicationTemplateView>> ListTemplatesAsync(CancellationToken cancellationToken);

    Task<PublicationTemplateView?> FindTemplateAsync(Guid id, CancellationToken cancellationToken);

    Task<PublicationTemplate?> FindTemplateEntityAsync(Guid id, CancellationToken cancellationToken);

    Task<PublicationTemplateView> AddTemplateAsync(PublicationTemplate draft, CancellationToken cancellationToken);

    Task<PublicationTemplateView> UpdateTemplateAsync(PublicationTemplate changed, CancellationToken cancellationToken);
}

/// <summary>
/// TPL-07 and TPL-08. The rule with teeth is the limit: a template is saved only if it renders
/// inside its channel's limit with the sample the client sends, or — with no sample — with the
/// placeholders left empty, which is the shortest text it can ever produce. A template that
/// cannot fit is refused now, not discovered when somebody pastes it into LinkedIn.
/// </summary>
public sealed class PublicationHandlers(IPublicationDirectory publications, ICurrentTenant currentTenant)
{
    public Task<IReadOnlyList<ChannelView>> ListChannelsAsync(CancellationToken cancellationToken) =>
        publications.ListChannelsAsync(cancellationToken);

    public async Task<ChannelView> CreateChannelAsync(ChannelDraft draft, CancellationToken cancellationToken)
    {
        var key = (draft.Key ?? string.Empty).Trim().ToLowerInvariant();

        if (!IsValidKey(key))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The channel key is 2 to 20 lowercase letters, digits or dashes.",
                field: "key");
        }

        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The channel needs a name.", field: "name");
        }

        var channel = new PublicationChannel { TenantId = TenantId(), Key = key, Name = draft.Name.Trim() };

        return await publications.AddChannelAsync(channel, cancellationToken);
    }

    public async Task<ChannelView> UpdateChannelAsync(
        Guid id, Primitives.Patch<string> name, Primitives.Patch<bool> active, CancellationToken cancellationToken)
    {
        var channel = await publications.FindChannelEntityAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The channel does not exist.");

        if (name.IsSet)
        {
            if (string.IsNullOrWhiteSpace(name.Value))
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "The channel needs a name.", field: "name");
            }

            channel.Name = name.Value.Trim();
        }

        if (active.IsSet)
        {
            channel.Active = active.Value;
        }

        return await publications.UpdateChannelAsync(channel, cancellationToken);
    }

    public Task<IReadOnlyList<PublicationTemplateView>> ListTemplatesAsync(CancellationToken cancellationToken) =>
        publications.ListTemplatesAsync(cancellationToken);

    public async Task<PublicationTemplateView> CreateTemplateAsync(
        PublicationTemplateDraft draft, CancellationToken cancellationToken)
    {
        var channel = await publications.FindChannelEntityAsync(draft.ChannelId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The channel does not exist.", field: "channelId");

        if (!channel.Active)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The channel is not active.", field: "channelId");
        }

        var template = new PublicationTemplate { TenantId = TenantId(), ChannelId = channel.Id };
        Apply(template, draft);

        return await publications.AddTemplateAsync(template, cancellationToken);
    }

    public async Task<PublicationTemplateView> UpdateTemplateAsync(
        Guid id, PublicationTemplateDraft draft, CancellationToken cancellationToken)
    {
        var template = await publications.FindTemplateEntityAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The template does not exist.");

        var channel = await publications.FindChannelEntityAsync(draft.ChannelId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The channel does not exist.", field: "channelId");

        if (!channel.Active)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The channel is not active.", field: "channelId");
        }

        template.ChannelId = channel.Id;
        Apply(template, draft);

        return await publications.UpdateTemplateAsync(template, cancellationToken);
    }

    private static void Apply(PublicationTemplate template, PublicationTemplateDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The template needs a name.", field: "name");
        }

        if (string.IsNullOrWhiteSpace(draft.TitlePattern))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The title pattern is required.", field: "titlePattern");
        }

        if (string.IsNullOrWhiteSpace(draft.BodyTemplate))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The body is required.", field: "bodyTemplate");
        }

        if (draft.CharacterLimit is < 20 or > 20_000)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The character limit is between 20 and 20000.",
                field: "characterLimit");
        }

        var declared = (draft.RequiredFields ?? [])
            .Where(field => !string.IsNullOrWhiteSpace(field))
            .Select(field => field.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var used = PublicationRenderer.Placeholders(draft.TitlePattern)
            .Concat(PublicationRenderer.Placeholders(draft.BodyTemplate))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var unused = declared.Where(field => !used.Contains(field, StringComparer.Ordinal)).ToList();

        if (unused.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"These fields are declared as required but no placeholder uses them: {string.Join(", ", unused)}.",
                field: "requiredFields");
        }

        var values = draft.SampleValues ?? new Dictionary<string, string>(StringComparer.Ordinal);

        // With no sample, placeholders render empty: the shortest text this template can produce.
        var title = PublicationRenderer.Render(draft.TitlePattern, values, used);
        var body = PublicationRenderer.Render(draft.BodyTemplate, values, used);
        var length = PublicationRenderer.Length($"{title}\n{body}");

        if (length > draft.CharacterLimit)
        {
            throw new DomainException(
                ErrorCodes.PublicationTooLong,
                $"The rendered text is {length} characters and the limit is {draft.CharacterLimit}.",
                field: "bodyTemplate");
        }

        template.Name = draft.Name.Trim();
        template.TitlePattern = draft.TitlePattern;
        template.BodyTemplate = draft.BodyTemplate;
        template.CharacterLimit = draft.CharacterLimit;
        template.RequiredFields = declared;
    }

    private Guid TenantId() =>
        currentTenant.TenantId ?? throw new InvalidOperationException("A publication catalog lives inside a tenant; none is bound.");

    private static bool IsValidKey(string key) =>
        key.Length is >= 2 and <= 20 &&
        key.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');
}


