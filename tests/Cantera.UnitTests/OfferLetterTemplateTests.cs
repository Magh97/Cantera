using Cantera.Application.Offers;

namespace Cantera.UnitTests;

/// <summary>
/// OFF-05. The renderer replaces what it knows and leaves what it does not. A brace that survives is
/// a letter somebody must fix; dropping it silently is worse.
/// </summary>
public sealed class OfferLetterTemplateTests
{
    [Fact]
    public void Known_placeholders_are_replaced()
    {
        var text = OfferLetterTemplate.Render(
            "Hola {candidato}, te esperamos en {empresa}.",
            new Dictionary<string, string> { ["candidato"] = "Ana", ["empresa"] = "Acme" });

        Assert.Equal("Hola Ana, te esperamos en Acme.", text);
    }

    [Fact]
    public void Unknown_placeholders_stay_visible()
    {
        var text = OfferLetterTemplate.Render(
            "Hola {candidato}, {desconocido}",
            new Dictionary<string, string> { ["candidato"] = "Ana" });

        Assert.Equal("Hola Ana, {desconocido}", text);
    }

    [Fact]
    public void The_default_letter_carries_the_offer()
    {
        var text = OfferLetterTemplate.Render(
            OfferLetterTemplate.Default,
            new Dictionary<string, string>
            {
                ["candidato"] = "Ana",
                ["empresa"] = "Acme",
                ["puesto"] = "Ejecutiva",
                ["unidad"] = "Operaciones",
                ["salario"] = "MXN 38,000.00",
                ["inicio"] = "10/01/2028",
                ["tipo"] = "Permanente",
                ["beneficios"] = "Seguro",
                ["vence"] = "11/12/2026",
            });

        Assert.Contains("Ana", text);
        Assert.Contains("MXN 38,000.00", text);
        Assert.DoesNotContain("{", text);
    }
}
