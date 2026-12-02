namespace Cantera.Application.Catalogs.Documents;

/// <summary>
/// The six types every tenant is born with (SCHEMA.md section 6). Data, not schema: the client
/// can rename them, retire them, or add its own.
/// </summary>
public static class DocumentCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name)> FixedTypes =
    [
        ("identification", "Identificación oficial"),
        ("address_proof", "Comprobante de domicilio"),
        ("tax_certificate", "Constancia fiscal"),
        ("degree", "Título o cédula"),
        ("background_check", "Resultado de antecedentes"),
        ("other", "Otro"),
    ];
}
