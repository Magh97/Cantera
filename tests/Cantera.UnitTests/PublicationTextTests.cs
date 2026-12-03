using Cantera.Application.Vacancies;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;

namespace Cantera.UnitTests;

/// <summary>
/// TPL-09 and RN-25 without a database: the text is produced or refused, and a placeholder with no
/// value stops the render instead of leaking a brace into something a candidate will read.
/// </summary>
public sealed class PublicationTextTests
{
    private static readonly VacancySnapshot Snapshot = new(
        "Gerencia de cuentas clave",
        "Sostener las cuentas del corredor norte",
        "Responsable de la relación con las cuentas de mayor facturación.",
        42000m,
        58000m,
        1,
        ["Plan anual de cuenta", "Negociación de renovaciones"],
        [new VacancySkill("CRM", true)],
        ["Carta de antecedentes"],
        "Gerencia de cuentas clave",
        "Operaciones comerciales");

    [Fact]
    public void Every_placeholder_is_replaced_and_none_is_left_behind()
    {
        var render = PublicationText.Render(
            "{puesto} · {unidad}",
            "Banda: {banda}.\n{responsabilidades}",
            1300,
            Snapshot,
            "MXN");

        Assert.Equal("Gerencia de cuentas clave · Operaciones comerciales", render.Title);
        Assert.Contains("$42,000.00 – $58,000.00", render.Body, StringComparison.Ordinal);
        Assert.Contains("• Plan anual de cuenta", render.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("{", render.Title + render.Body, StringComparison.Ordinal);
        Assert.Equal(render.Title.Length + 2 + render.Body.Length, render.Length);
    }

    [Fact]
    public void A_placeholder_without_a_value_stops_the_render_and_names_it()
    {
        var failure = Assert.Throws<DomainException>(() => PublicationText.Render(
            "{puesto}",
            "Sueldo pretendido: {sueldo}",
            1300,
            Snapshot,
            "MXN"));

        Assert.Equal(ErrorCodes.TemplatePlaceholderUnknown, failure.Code);
        Assert.Equal("sueldo", failure.Field);
        Assert.Contains("{sueldo}", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_text_over_the_channel_limit_is_refused_with_both_numbers()
    {
        var failure = Assert.Throws<DomainException>(() => PublicationText.Render(
            "{puesto}",
            new string('a', 200),
            150,
            Snapshot,
            "MXN"));

        Assert.Equal(ErrorCodes.PublicationTooLong, failure.Code);
        Assert.Equal("bodyTemplate", failure.Field);
    }

    [Fact]
    public void A_channel_without_a_limit_accepts_any_length()
    {
        var render = PublicationText.Render("{puesto}", new string('a', 500), 0, Snapshot, "MXN");

        Assert.Equal(500, render.Body.Length);
    }
}
