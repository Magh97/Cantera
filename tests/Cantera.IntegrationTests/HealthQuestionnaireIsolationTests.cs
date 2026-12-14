using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// The dashboard and the portal read "the published questionnaire", not "a published questionnaire".
/// The test runs on the container's owner connection, which is a superuser and therefore ignores
/// row-level security: only the query's own tenant predicate keeps the other tenants' published
/// versions out. The development database, provisioned by the Docker image, is a superuser too, so
/// this is the isolation the demo and the dev flows rely on.
/// </summary>
public sealed class HealthQuestionnaireIsolationTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public HealthQuestionnaireIsolationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_published_questionnaire_is_the_bound_tenants_where_row_level_security_is_bypassed()
    {
        await using var provider = _fixture.BuildServices(PostgresFixture.LoginSlug, _fixture.OwnerConnectionString);
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(_fixture.Login.Id);

        var directory = scope.ServiceProvider.GetRequiredService<IHealthQuestionnaireDirectory>();
        var published = await directory.GetPublishedAsync(CancellationToken.None);

        await using var db = _fixture.CreateContext(_fixture.OwnerConnectionString);
        var expected = await db.HealthQuestionnaires.AsNoTracking()
            .Where(row => row.TenantId == _fixture.Login.Id
                && row.Status == HealthQuestionnaireStatus.Published)
            .Select(row => row.Id)
            .SingleAsync();

        Assert.NotNull(published);
        Assert.Equal(expected, published.Id);
    }

    [Fact]
    public async Task The_editor_list_is_the_bound_tenants_where_row_level_security_is_bypassed()
    {
        await using var provider = _fixture.BuildServices(PostgresFixture.LoginSlug, _fixture.OwnerConnectionString);
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(_fixture.Login.Id);

        var directory = scope.ServiceProvider.GetRequiredService<IHealthQuestionnaireDirectory>();
        var list = await directory.ListAsync(CancellationToken.None);

        await using var db = _fixture.CreateContext(_fixture.OwnerConnectionString);
        var expected = await db.HealthQuestionnaires.AsNoTracking()
            .Where(row => row.TenantId == _fixture.Login.Id)
            .Select(row => row.Id)
            .ToListAsync();

        Assert.Equal(expected.OrderBy(id => id), list.Select(row => row.Id).OrderBy(id => id));
    }
}
