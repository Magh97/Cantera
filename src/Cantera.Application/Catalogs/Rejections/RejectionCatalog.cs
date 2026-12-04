namespace Cantera.Application.Catalogs.Rejections;

/// <summary>
/// PIP-07 and SCHEMA.md section 6. The six reasons every tenant is born with. They are data, not an
/// enum: a tenant can add its own, and a report groups by the code rather than by a translated word.
/// </summary>
public static class RejectionCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name)> FixedReasons =
    [
        ("insufficient_profile", "Perfil insuficiente"),
        ("salary_expectation", "Expectativa salarial"),
        ("no_response", "Sin respuesta"),
        ("no_show", "No se presentó"),
        ("process_closed", "Proceso cerrado"),
        ("other", "Otro"),
    ];
}
