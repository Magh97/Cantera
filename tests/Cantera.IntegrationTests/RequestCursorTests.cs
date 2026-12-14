using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// The requests list pages by the id of the last row, seeking after its (createdAt, id). The
/// cursor and the offset are mutually exclusive, and a malformed cursor is a field error.
/// </summary>
public sealed class RequestCursorTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private static readonly string[] OneResponsibility = ["Atender la operación"];

    private readonly PostgresFixture _fixture;

    public RequestCursorTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Cursor_pages_requests_without_repeating_or_skipping()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "CURSOR");
        var position = await PositionAsync(client, "CURSOR", unit);
        var template = await TemplateAsync(client, "CURSOR", position);

        var created = new List<Guid>();

        for (var index = 1; index <= 5; index++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/requests", new
            {
                kind = "new",
                positionId = position,
                templateId = template,
                headcount = 1,
                targetStartDate = "2027-01-15",
                justification = $"Refuerzo {index} para el corredor norte del siguiente trimestre",
                budgetMonthly = "30000.0000",
                fundingSource = "Presupuesto de operación",
            }, CancellationToken.None);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None);
            created.Add(body!.Id);
        }

        var first = await PageAsync(client, 2, null);
        var second = await PageAsync(client, 2, first[^1].Request.Id);
        var third = await PageAsync(client, 2, second[^1].Request.Id);

        var paged = first.Concat(second).Concat(third).Select(item => item.Request.Id).ToList();

        Assert.Equal(2, first.Count);
        Assert.Equal(2, second.Count);
        Assert.Single(third);
        Assert.Equal(5, paged.Distinct().Count());
        Assert.All(created, id => Assert.Contains(id, paged));
        Assert.DoesNotContain(first[^1].Request.Id, second.Select(item => item.Request.Id));
    }

    [Fact]
    public async Task Cursor_and_skip_together_are_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var response = await client.GetAsync(
            $"/api/v1/requests?take=2&skip=1&cursor={Guid.NewGuid():D}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("cursor", body.Field);
    }

    [Fact]
    public async Task A_malformed_cursor_is_a_validation_failure_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var response = await client.GetAsync("/api/v1/requests?take=2&cursor=not-a-guid", CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("cursor", body.Field);
    }

    private static async Task<List<RequestListBody>> PageAsync(HttpClient client, int take, Guid? cursor)
    {
        var path = $"/api/v1/requests?status=draft&take={take}";

        if (cursor is { } id)
        {
            path += $"&cursor={id:D}";
        }

        var response = await client.GetAsync(path, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<RequestListBody>>(CancellationToken.None))!;
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"cursor-{Guid.NewGuid():N}"[..20] + "@login.test";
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

    private static async Task<Guid> UnitAsync(HttpClient client, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code, name = $"Unidad {code}" }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"{code}-P", title = $"Puesto {code}", unitId, singleHeadcount = false },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> TemplateAsync(HttpClient client, string name, Guid positionId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/job-templates", new
        {
            name = $"Plantilla {name}",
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

    private sealed record RequestListBody(RequestBody Request);

    private sealed record RequestBody(Guid Id);

    private sealed record IdBody(Guid Id);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
