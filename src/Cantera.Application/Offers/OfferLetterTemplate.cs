namespace Cantera.Application.Offers;

/// <summary>
/// OFF-05. The letter is text with placeholders, from the tenant template or the built-in one. A
/// placeholder the renderer does not know is left visible on purpose: a letter with a brace is a
/// letter somebody must fix, and a silently dropped word is worse.
/// </summary>
public static class OfferLetterTemplate
{
    public const string Default = """
        Estimado(a) {candidato}:

        {empresa} se complace en extenderle una oferta para el puesto de {puesto} en {unidad}.

        Salario mensual bruto: {salario}
        Fecha de inicio: {inicio}
        Tipo de contrato: {tipo}
        Beneficios: {beneficios}

        La oferta vence el {vence}.

        Atentamente,
        {empresa}
        """;

    public static string Render(string template, IReadOnlyDictionary<string, string> values)
    {
        var text = template;

        foreach (var (key, value) in values)
        {
            text = text.Replace("{" + key + "}", value, StringComparison.Ordinal);
        }

        return text;
    }
}

public sealed record OfferLetter(byte[] Content, string FileName);
