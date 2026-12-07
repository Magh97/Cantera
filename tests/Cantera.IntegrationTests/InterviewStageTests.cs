using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-055. A template without stages reads the global catalog; adding one turns the template's own
/// list on, a duplicate key and a recruiter are refused, and deactivating keeps the row.
/// </summary>
public sealed class InterviewStageTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public InterviewStageTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_template_reads_the_catalog_until_it_has_its_own_stages()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var templateId = await TemplateAsync(admin);

        var catalog = await admin.GetFromJsonAsync<List<StageBody>>(
            $"/api/v1/job-templates/{templateId}/interview-stages", CancellationToken.None);
        Assert.NotNull(catalog);
        Assert.Equal(3, catalog.Count);
        Assert.All(catalog, row => Assert.False(row.Configured));

        var created = await Created<StageBody>(admin, $"/api/v1/job-templates/{templateId}/interview-stages", new
        {
            key = "technical-extra",
            name = "Entrevista técnica extra",
            position = 2,
            evaluatorLevel = 2,
            required = true,
        });
        Assert.True(created.Configured);
        Assert.Equal(2, created.EvaluatorLevel);

        var own = await admin.GetFromJsonAsync<List<StageBody>>(
            $"/api/v1/job-templates/{templateId}/interview-stages", CancellationToken.None);
        var only = Assert.Single(own!);
        Assert.Equal("technical-extra", only.Key);

        var duplicate = await admin.PostAsJsonAsync(
            $"/api/v1/job-templates/{templateId}/interview-stages",
            new { key = "technical-extra", name = "Otra", position = 3 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.StatusCode);

        var updated = await admin.PatchAsJsonAsync(
            $"/api/v1/interview-stages/{created.Id}",
            new { name = "Técnica con panel", required = false },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedBody = await updated.Content.ReadFromJsonAsync<StageBody>(CancellationToken.None);
        Assert.Equal("Técnica con panel", updatedBody!.Name);
        Assert.False(updatedBody.Required);

        var deactivated = await admin.DeleteAsync(
            $"/api/v1/interview-stages/{created.Id}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<StageBody>(CancellationToken.None))!.Active);
    }

    [Fact]
    public async Task A_recruiter_cannot_configure_the_stages()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var templateId = await TemplateAsync(admin);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"stages-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var response = await recruiter.GetAsync(
            $"/api/v1/job-templates/{templateId}/interview-stages", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<Guid> TemplateAsync(HttpClient admin)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"IS-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"IS-{suffix}-P",
            title = $"Puesto {suffix}",
            unitId = unit.Id,
            singleHeadcount = false,
        });
        var template = await Created<IdBody>(admin, "/api/v1/job-templates", new
        {
            name = $"Plantilla {suffix}",
            purpose = "Sostener el servicio",
            description = "Responsable de una parte concreta del servicio.",
            positionId = position.Id,
            salaryMin = "30000.0000",
            salaryMax = "40000.0000",
            responsibilities = Responsibilities,
            skills = Array.Empty<object>(),
        });

        return template.Id;
    }

    private static async Task<T> Created<T>(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body, CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {content}");

        return (await response.Content.ReadFromJsonAsync<T>(CancellationToken.None))!;
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record IdBody(Guid Id);

    private sealed record StageBody(
        Guid? Id,
        string Key,
        string Name,
        short Position,
        short EvaluatorLevel,
        bool Required,
        bool Active,
        bool Configured);

    private sealed record TokenBody(string AccessToken);
}
