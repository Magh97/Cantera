using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Common;

namespace Cantera.IntegrationTests;

/// <summary>
/// NFR-1.4. The report handler accepts the range the requirement measures: 24 months, the same
/// window the retention policy keeps. One day past that is refused as a field error, so the screen
/// cannot ask for a range that reads history the tenant no longer keeps.
/// </summary>
public sealed class ReportRangeTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public ReportRangeTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_24_month_range_is_accepted()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory);

        var to = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);
        var from = to.AddMonths(-24);

        var response = await admin.GetAsync(
            $"/api/v1/reports/funnel?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task One_day_past_24_months_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory);

        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);
        var from = today.AddMonths(-24);
        var to = today.AddDays(1);

        var response = await admin.GetAsync(
            $"/api/v1/reports/funnel?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var failure = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal(ErrorCodes.ValidationFailed, failure!.Code);
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record ErrorBody(string Code);

    private sealed record TokenBody(string AccessToken);
}
