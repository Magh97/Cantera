using Cantera.Domain.Common;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Cantera.Application.Catalogs.Publications;

/// <summary>
/// TPL-09's engine, kept here because T-019 needs it to refuse a template that cannot fit any
/// vacancy. A placeholder is <c>{name}</c>; every one is replaced or the render fails naming it,
/// and a partial text is never returned (RN-25).
/// </summary>
public static partial class PublicationRenderer
{
    [GeneratedRegex(@"\{([a-zA-Z][a-zA-Z0-9_]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    public static IReadOnlyList<string> Placeholders(string pattern) =>
        PlaceholderPattern().Matches(pattern).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Replaces every placeholder with its value. A missing value is a refusal naming the
    /// placeholder, not an empty string: a publication that reads "Sueldo: " is worse than one
    /// that refuses to render.
    /// </summary>
    public static string Render(
        string pattern,
        IReadOnlyDictionary<string, string> values,
        IReadOnlyCollection<string>? allowBlank = null)
    {
        var missing = new List<string>();

        var rendered = PlaceholderPattern().Replace(pattern, match =>
        {
            var name = match.Groups[1].Value;

            if (values.TryGetValue(name, out var value))
            {
                return value;
            }

            if (allowBlank?.Contains(name, StringComparer.Ordinal) == true)
            {
                return string.Empty;
            }

            missing.Add(name);
            return match.Value;
        });

        if (missing.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.TemplatePlaceholderUnknown,
                $"The template uses placeholders with no value: {string.Join(", ", missing.Distinct(StringComparer.Ordinal))}.",
                field: "bodyTemplate");
        }

        return rendered;
    }

    /// <summary>Counts what a reader sees, not what UTF-16 stores: an emoji is one character.</summary>
    public static int Length(string text) => new StringInfo(text).LengthInTextElements;
}
