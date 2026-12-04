using System.Text.RegularExpressions;

namespace Cantera.Application.Notifications;

/// <summary>
/// NOT-01. Replaces the variables it knows and leaves the others visible. An empty string is a
/// template that looks finished and says nothing; `{puesto}` in the sent mail says exactly which
/// value was missing.
/// </summary>
public static partial class NotificationRenderer
{
    [GeneratedRegex(@"\{([a-zA-Z0-9_]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    public static string Render(string template, IReadOnlyDictionary<string, string> values) =>
        Token().Replace(
            template ?? string.Empty,
            match => values.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
}
