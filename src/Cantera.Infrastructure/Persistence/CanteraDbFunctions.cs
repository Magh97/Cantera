namespace Cantera.Infrastructure.Persistence;

/// <summary>
/// The immutable wrapper over <c>unaccent</c> that the trigram indexes are built on. PostgreSQL
/// refuses an expression index over a STABLE function, and the extension's <c>unaccent</c> is
/// STABLE; the database function in the SearchTrigrams migration is IMMUTABLE and STRICT.
/// </summary>
public static class CanteraDbFunctions
{
    public static string Unaccent(string value) =>
        throw new NotSupportedException("This method is translated to SQL by EF Core.");
}
