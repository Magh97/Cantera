using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Search;

namespace Cantera.IntegrationTests;

/// <summary>
/// The global search reads unaccented text through an IMMUTABLE wrapper so the trigram indexes
/// apply. The test seeds an accented name, searches its unaccented form and exercises every
/// branch of the query: requests, candidates, vacancies and employees.
/// </summary>
public sealed class SearchTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public SearchTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Search_finds_an_accented_name_through_the_immutable_unaccent()
    {
        var email = $"garcia-{Guid.NewGuid():N}@example.test";

        var candidate = new Candidate
        {
            TenantId = _fixture.Acme.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register("García Núñez", email, phone: null);

        await using var db = _fixture.CreateContext();

        await using (var seed = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            db.Candidates.Add(candidate);
            await db.SaveChangesAsync();
            await seed.CommitAsync();
        }

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        var directory = new EfSearchDirectory(db, tenant);

        var hits = await directory.SearchAsync("garcia", 5, CancellationToken.None);

        var hit = Assert.Single(hits, row => row.Kind == "candidate");
        Assert.Equal(candidate.Id, hit.Id);
        Assert.Equal("García Núñez", hit.Title);
        Assert.Equal(email, hit.Subtitle);
    }
}
