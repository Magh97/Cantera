using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-003. A unit carries a kind and a named lead. The lead is assigned through the endpoint,
/// appears in the chart with its holder data and leaves one audit entry with the reason.
/// </summary>
public sealed class UnitLeadTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public UnitLeadTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_unit_lead_is_assigned_shown_in_the_chart_and_audited()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..6];

        var unit = await CreatedAsync<UnitBody>(
            client,
            "/api/v1/org-units",
            new { code = $"lead-{suffix}", name = "Dirección de operaciones", kind = "direction" });

        Assert.Equal("direction", unit.Kind);

        var position = await CreatedAsync<PositionBody>(
            client,
            "/api/v1/positions",
            new { code = $"lead-pos-{suffix}", title = "Dirección", unitId = unit.Id });

        var employee = await CreatedAsync<EmployeeBody>(
            client,
            "/api/v1/employees",
            new
            {
                employeeNumber = $"lead-emp-{suffix}",
                fullName = "Ana Directora",
                positionId = position.Id,
                hireDate = "2024-01-10",
            });

        var updated = await client.PatchAsJsonAsync(
            $"/api/v1/org-units/{unit.Id}",
            new { managerEmployeeId = employee.Id },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedUnit = await updated.Content.ReadFromJsonAsync<UnitBody>(Json, CancellationToken.None);
        Assert.Equal(employee.Id, updatedUnit!.ManagerEmployeeId);

        var chart = await client.GetFromJsonAsync<JsonElement>("/api/v1/org-chart", Json, CancellationToken.None);
        var node = FindUnit(chart.GetProperty("roots"), unit.Id);
        Assert.NotEqual(JsonValueKind.Undefined, node.ValueKind);
        Assert.Equal("Ana Directora", node.GetProperty("manager").GetProperty("fullName").GetString());
        Assert.Equal("direction", node.GetProperty("kind").GetString());

        var audit = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/audit?entity=org_unit&entityId={unit.Id}", Json, CancellationToken.None);

        Assert.Contains(
            audit.EnumerateArray(),
            entry => entry.GetProperty("action").GetString() == "update"
                && entry.GetProperty("reason").GetString() == "unit lead changed");
    }

    private static JsonElement FindUnit(JsonElement units, Guid id)
    {
        foreach (var unit in units.EnumerateArray())
        {
            if (unit.GetProperty("id").GetGuid() == id)
            {
                return unit;
            }

            var found = FindUnit(unit.GetProperty("children"), id);

            if (found.ValueKind != JsonValueKind.Undefined)
            {
                return found;
            }
        }

        return default;
    }

    private static async Task<T> CreatedAsync<T>(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, CancellationToken.None))!;
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record UnitBody(Guid Id, string Code, string Name, string Kind, Guid? ManagerEmployeeId);

    private sealed record PositionBody(Guid Id);

    private sealed record EmployeeBody(Guid Id);

    private sealed record TokenBody(string AccessToken);
}
