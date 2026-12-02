using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-018. Editing produces version 2 and version 1 stays readable with the text it had, which
/// is the mechanism a published vacancy will rely on in T-038. The band is refused with its own
/// code before Postgres has to say it, and money travels as a string.
/// </summary>
public sealed class TemplateEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public TemplateEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Editing_a_template_produces_version_two_and_version_one_survives_unchanged()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "TPLVER");

        var created = await CreateTemplateAsync(client, position, "Analista de almacén", 18_000m, 24_500m);
        Assert.Equal(1, created.Version);

        var revised = await client.PatchAsJsonAsync(
            $"/api/v1/job-templates/{created.Id}",
            Body(position, "Analista de almacén", 19_000m, 26_000m),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
        var version2 = await revised.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None);
        Assert.Equal(2, version2!.Version);
        Assert.NotEqual(created.Id, version2.Id);

        // The old row is still there, retired, with its own band: this is what a vacancy keeps.
        var original = await client.GetFromJsonAsync<TemplateBody>($"/api/v1/job-templates/{created.Id}", Json, CancellationToken.None);
        Assert.NotNull(original);
        Assert.False(original.Active);
        Assert.Equal(1, original.Version);
        Assert.Equal("18000.0000", original.SalaryMin);
    }

    [Fact]
    public async Task Money_leaves_as_a_string_with_four_decimals()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "TPLMONEY");

        var created = await CreateTemplateAsync(client, position, "Puesto con banda", 24_500m, 30_000m);

        using var raw = await client.GetAsync($"/api/v1/job-templates/{created.Id}", CancellationToken.None);
        var json = await raw.Content.ReadAsStringAsync(CancellationToken.None);

        Assert.Contains("\"salaryMin\":\"24500.0000\"", json, StringComparison.Ordinal);
        Assert.Contains("\"salaryMax\":\"30000.0000\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_maximum_below_the_minimum_is_refused_with_the_band_code()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "TPLBAND");

        var response = await client.PostAsJsonAsync(
            "/api/v1/job-templates",
            Body(position, "Banda invertida", 30_000m, 20_000m),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("SALARY_BAND_INVALID", body!.Code);
        Assert.Equal("salaryMax", body.Field);
    }

    [Fact]
    public async Task A_template_without_responsibilities_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "TPLNORESP");

        var response = await client.PostAsJsonAsync(
            "/api/v1/job-templates",
            new
            {
                name = "Sin responsabilidades",
                purpose = "Propósito",
                description = "Descripción",
                positionId = position,
                salaryMin = 10000m,
                salaryMax = 20000m,
                responsibilities = Array.Empty<string>(),
                skills = Array.Empty<object>(),
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("responsibilities", body!.Field);
    }

    [Fact]
    public async Task The_catalog_reads_active_versions_only_and_returns_the_position_title()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "TPLLIST");

        var created = await CreateTemplateAsync(client, position, "Con título de puesto", 10_000m, 12_000m);
        await client.PatchAsJsonAsync(
            $"/api/v1/job-templates/{created.Id}", Body(position, "Con título de puesto", 10_500m, 12_500m), CancellationToken.None);

        var catalog = await client.GetFromJsonAsync<List<TemplateBody>>("/api/v1/job-templates", Json, CancellationToken.None);

        var current = catalog!.Single(template => template.Name == "Con título de puesto");
        Assert.Equal(2, current.Version);
        Assert.True(current.Active);
        Assert.Equal("Puesto TPLLIST-P", current.PositionTitle);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"tpl-{Guid.NewGuid():N}"[..14] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static object Body(Guid positionId, string name, decimal min, decimal max) => new
    {
        name,
        purpose = "Mantener el inventario al día",
        description = "Recibe, registra y despacha mercancía.",
        positionId,
        salaryMin = min,
        salaryMax = max,
        responsibilities = new[] { "Verificar existencias", "Registrar entradas" },
        skills = new object[]
        {
            new { name = "Excel", required = true },
            new { name = "Montacargas", required = false },
        },
    };

    private static async Task<TemplateBody> CreateTemplateAsync(
        HttpClient client, Guid positionId, string name, decimal min, decimal max)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/job-templates", Body(positionId, name, min, max), CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None))!;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code)
    {
        var unit = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code = $"{code}-U", name = $"Unidad {code}" }, CancellationToken.None);
        unit.EnsureSuccessStatusCode();
        var unitId = (await unit.Content.ReadFromJsonAsync<UnitBody>(Json, CancellationToken.None))!.Id;

        var position = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"{code}-P", title = $"Puesto {code}-P", unitId, singleHeadcount = false },
            CancellationToken.None);
        position.EnsureSuccessStatusCode();

        return (await position.Content.ReadFromJsonAsync<PositionBody>(Json, CancellationToken.None))!.Id;
    }

    private sealed record TemplateBody(
        Guid Id,
        string Name,
        string Purpose,
        string Description,
        Guid PositionId,
        string PositionTitle,
        string SalaryMin,
        string SalaryMax,
        int Version,
        bool Active,
        List<string> Responsibilities,
        List<SkillBody> Skills);

    private sealed record SkillBody(string Name, bool Required);

    private sealed record UnitBody(Guid Id);

    private sealed record PositionBody(Guid Id);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
