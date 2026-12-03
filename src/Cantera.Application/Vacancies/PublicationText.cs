using System.Globalization;
using System.Text.RegularExpressions;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;

namespace Cantera.Application.Vacancies;

public sealed record PublicationRender(string Title, string Body, int Length);

/// <summary>
/// TPL-09 and RN-25. Every placeholder is replaced or the render fails: a text that keeps
/// <c>{puesto}</c> because nobody resolved it is a text a candidate will read, and one that drops the
/// placeholder silently is worse — the sentence still parses, so nobody notices the missing fact.
/// </summary>
public static partial class PublicationText
{
    [GeneratedRegex(@"\{([a-zA-Z0-9_]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    public static PublicationRender Render(
        string titlePattern,
        string bodyTemplate,
        int characterLimit,
        VacancySnapshot snapshot,
        string currency)
    {
        var values = Values(snapshot, currency);

        var title = Replace(titlePattern, values);
        var body = Replace(bodyTemplate, values);
        var length = title.Length + 2 + body.Length;

        if (characterLimit > 0 && length > characterLimit)
        {
            throw new DomainException(
                ErrorCodes.PublicationTooLong,
                $"The text has {length} characters and the channel allows {characterLimit}. Shorten it or choose another channel.",
                field: "bodyTemplate");
        }

        return new PublicationRender(title, body, length);
    }

    private static string Replace(string pattern, Dictionary<string, string> values) =>
        Placeholder().Replace(pattern, match =>
        {
            var key = match.Groups[1].Value;

            if (!values.TryGetValue(key, out var value))
            {
                throw new DomainException(
                    ErrorCodes.TemplatePlaceholderUnknown,
                    $"The placeholder {{{key}}} has no value in this vacancy. Nothing was published.",
                    field: key);
            }

            return value;
        });

    private static Dictionary<string, string> Values(VacancySnapshot snapshot, string currency) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["puesto"] = snapshot.PositionTitle,
        ["unidad"] = snapshot.UnitName,
        ["nombre"] = snapshot.Name,
        ["proposito"] = snapshot.Purpose,
        ["descripcion"] = snapshot.Description,
        ["banda"] = $"{Amount(snapshot.SalaryMin, currency)} – {Amount(snapshot.SalaryMax, currency)}",
        ["responsabilidades"] = string.Join("\n", snapshot.Responsibilities.Select(line => $"• {line}")),
        ["documentos"] = string.Join(", ", snapshot.Documents),
        ["visibilidad"] = snapshot.Skills.Count > 0
            ? string.Join(", ", snapshot.Skills.Select(skill => skill.Name))
            : string.Empty,
    };

    private static string Amount(decimal value, string currency) =>
        currency == "MXN"
            ? $"${value.ToString("N2", CultureInfo.InvariantCulture)}"
            : $"{value.ToString("N2", CultureInfo.InvariantCulture)} {currency}";
}
