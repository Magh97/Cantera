namespace Cantera.Application.Catalogs.Publications;

/// <summary>
/// The channels every tenant is born with (SCHEMA.md section 6). They are data, not schema: a
/// tenant can rename or deactivate them, and a custom channel is added through the same
/// catalogue. The keys are the stable identifier the seed and the API share.
/// </summary>
public static class PublicationCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name)> FixedChannels =
    [
        ("linkedin", "LinkedIn"),
        ("indeed", "Indeed"),
        ("facebook", "Facebook"),
        ("other", "Otro"),
    ];
}
