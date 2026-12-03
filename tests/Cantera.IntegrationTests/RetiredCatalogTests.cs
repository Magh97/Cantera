using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-022. Retiring is not deleting: the row stays, the identifiers stay, and what already points
/// at it keeps resolving. What changes is that no new document can choose it — the selection list
/// stops offering it and the write refuses it.
/// </summary>
public sealed class RetiredCatalogTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Responsibilities = ["Una responsabilidad"];

    private readonly PostgresFixture _fixture;

    public RetiredCatalogTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_retired_position_leaves_the_selection_list_and_still_resolves_where_it_is_used()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "RET-U");
        var position = await PositionAsync(client, "RET-P", unit);
        var template = await TemplateAsync(client, "RET-T", position);

        var retired = await client.PatchAsJsonAsync(
            $"/api/v1/positions/{position}", new { active = false }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, retired.StatusCode);

        // The selection list stops offering it...
        var active = await client.GetFromJsonAsync<List<PositionBody>>("/api/v1/positions?active=true", Json, CancellationToken.None);
        Assert.DoesNotContain(active!, candidate => candidate.Id == position);

        // ...and the historical document that uses it still reads its title.
        var templateAfter = await client.GetFromJsonAsync<TemplateBody>($"/api/v1/job-templates/{template}", Json, CancellationToken.None);
        Assert.Equal("Puesto RET-P", templateAfter!.PositionTitle);

        // Asking for all of them still returns the retired one, flagged.
        var all = await client.GetFromJsonAsync<List<PositionBody>>("/api/v1/positions", Json, CancellationToken.None);
        Assert.False(all!.Single(candidate => candidate.Id == position).Active);
    }

    [Fact]
    public async Task A_new_position_cannot_be_created_under_a_retired_unit()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "RETPAR");

        await client.PatchAsJsonAsync($"/api/v1/org-units/{unit}", new { active = false }, CancellationToken.None);

        var refused = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = "RETPAR-P", title = "Puesto en unidad retirada", unitId = unit, singleHeadcount = false },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("unitId", body!.Field);
    }

    [Fact]
    public async Task Nobody_can_be_assigned_to_a_retired_position()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "RETEMP");
        var position = await PositionAsync(client, "RETEMP-P", unit);

        await client.PatchAsJsonAsync($"/api/v1/positions/{position}", new { active = false }, CancellationToken.None);

        var refused = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new
            {
                employeeNumber = "RET-1",
                fullName = "Persona en puesto retirado",
                positionId = position,
                hireDate = "2024-01-15",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("positionId", body!.Field);
    }

    [Fact]
    public async Task Reactivating_brings_it_back_to_the_selection_list()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "REACT");
        var position = await PositionAsync(client, "REACT-P", unit);

        await client.PatchAsJsonAsync($"/api/v1/positions/{position}", new { active = false }, CancellationToken.None);
        await client.PatchAsJsonAsync($"/api/v1/positions/{position}", new { active = true }, CancellationToken.None);

        var active = await client.GetFromJsonAsync<List<PositionBody>>("/api/v1/positions?active=true", Json, CancellationToken.None);
        Assert.Contains(active!, candidate => candidate.Id == position);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"ret-{Guid.NewGuid():N}"[..14] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<Guid> UnitAsync(HttpClient client, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code, name = $"Unidad {code}" }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<UnitBody>(Json, CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code, title = $"Puesto {code}", unitId, singleHeadcount = false },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PositionBody>(Json, CancellationToken.None))!.Id;
    }

    private static async Task<Guid> TemplateAsync(HttpClient client, string code, Guid positionId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/job-templates",
            new
            {
                name = $"Plantilla {code}",
                purpose = "Propósito",
                description = "Descripción",
                positionId,
                salaryMin = 10000m,
                salaryMax = 20000m,
                responsibilities = Responsibilities,
                skills = Array.Empty<object>(),
            },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None))!.Id;
    }

    private sealed record UnitBody(Guid Id);

    private sealed record PositionBody(Guid Id, string Code, bool Active);

    private sealed record TemplateBody(Guid Id, string PositionTitle);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}

