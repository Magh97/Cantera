namespace Cantera.Application.Search;

/// <summary>
/// One row of the global search. <c>Kind</c> is the entity family, so the client decides the route
/// without the API knowing the router: candidate, vacancy or employee.
/// </summary>
public sealed record SearchHit(string Kind, Guid Id, string Title, string Subtitle);

public sealed record SearchResults(IReadOnlyList<SearchHit> Hits);

public interface ISearchDirectory
{
    Task<IReadOnlyList<SearchHit>> SearchAsync(string term, int perGroup, CancellationToken cancellationToken);
}

/// <summary>
/// The topbar search. Two characters is the floor: one letter matches half the tenant, and a list
/// that long is not a search. Each family contributes at most five rows, so the panel stays a menu
/// and not a report.
/// </summary>
public sealed class SearchQueries(ISearchDirectory directory)
{
    public const int MinimumLength = 2;
    public const int PerGroup = 5;

    public async Task<SearchResults> HandleAsync(string? term, CancellationToken cancellationToken)
    {
        var clean = (term ?? string.Empty).Trim();

        if (clean.Length < MinimumLength)
        {
            return new SearchResults([]);
        }

        return new SearchResults(await directory.SearchAsync(clean, PerGroup, cancellationToken));
    }
}
