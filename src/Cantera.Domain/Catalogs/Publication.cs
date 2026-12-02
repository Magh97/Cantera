namespace Cantera.Domain.Catalogs;

/// <summary>
/// TPL-07. Where a vacancy is published. Four are seeded and marked builtin; a tenant may add
/// its own, and none of them is ever pushed through an API — the record says where a text was
/// pasted (ADR-0004).
/// </summary>
public sealed class PublicationChannel
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsBuiltin { get; set; }

    public bool Active { get; set; } = true;
}

/// <summary>
/// TPL-08. The pattern a publication text is rendered from, and the limit of the channel it is
/// meant for. The limit is stored rather than inferred from the channel because a channel's
/// limit changes and a template saved under the old one has to keep its own number.
/// </summary>
public sealed class PublicationTemplate
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ChannelId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string TitlePattern { get; set; } = string.Empty;

    public string BodyTemplate { get; set; } = string.Empty;

    public int CharacterLimit { get; set; }

    /// <summary>
    /// The fields the vacancy must supply for this template. Stored as jsonb because it is a
    /// list that belongs to the row, not a table with two columns and no readers.
    /// </summary>
    public List<string> RequiredFields { get; set; } = [];

    public bool Active { get; set; } = true;
}
