using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// The inbox tabs print two counts. They come from the same visibility scope and the same
/// can-decide rule as the list, so the number never disagrees with the rows behind it.
/// </summary>
public sealed class RequestSummaryTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private static readonly string[] OneResponsibility = ["Atender la operación"];

    private readonly PostgresFixture _fixture;

    public RequestSummaryTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_summary_matches_the_rows_the_inbox_can_read()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client);
        var position = await PositionAsync(client, unit);
        var template = await TemplateAsync(client, position);

        await CreateRequestAsync(client, position, template, 1);
        await CreateRequestAsync(client, position, template, 2);

        var summary = await client.GetFromJsonAsync<SummaryBody>(
            "/api/v1/requests/summary", CancellationToken.None);

        var all = await client.GetFromJsonAsync<List<RequestListItemBody>>(
            "/api/v1/requests?take=200", CancellationToken.None);

        var mine = await client.GetFromJsonAsync<List<RequestListItemBody>>(
            "/api/v1/requests?awaitingMe=true&take=200", CancellationToken.None);

        Assert.NotNull(summary);
        Assert.NotNull(all);
        Assert.NotNull(mine);
        Assert.Equal(2, summary.All);
        Assert.Equal(0, summary.AwaitingMe);
        Assert.Equal(summary.All, all.Count);
        Assert.Equal(summary.AwaitingMe, mine.Count);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"summary-{Guid.NewGuid():N}"[..20] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, email));

        return client;
    }

    private static async Task<string> TokenAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;
    }

    private static async Task<Guid> UnitAsync(HttpClient client)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code = $"SUM-{suffix}", name = $"Unidad {suffix}" },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, Guid unitId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"SUM-{suffix}", title = $"Puesto {suffix}", unitId, singleHeadcount = false },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> TemplateAsync(HttpClient client, Guid positionId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var response = await client.PostAsJsonAsync("/api/v1/job-templates", new
        {
            name = $"Plantilla {suffix}",
            purpose = "Cubrir la plaza",
            description = "Descripción del puesto",
            positionId,
            salaryMin = "15000.0000",
            salaryMax = "24000.0000",
            responsibilities = OneResponsibility,
            skills = Array.Empty<object>(),
        }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task CreateRequestAsync(
        HttpClient client, Guid positionId, Guid templateId, int index)
    {
        var response = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId,
            templateId,
            headcount = 1,
            targetStartDate = "2027-01-15",
            justification = $"Refuerzo {index} para el corredor norte del siguiente trimestre",
            budgetMonthly = "30000.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private sealed record SummaryBody(int All, int AwaitingMe);

    private sealed record RequestListItemBody(RequestBody Request);

    private sealed record RequestBody(Guid Id);

    private sealed record IdBody(Guid Id);

    private sealed record TokenBody(string AccessToken);
}
