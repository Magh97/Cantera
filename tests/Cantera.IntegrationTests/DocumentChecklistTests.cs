using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-020. The criterion: repeating a type in the same checklist returns VALIDATION_FAILED, and
/// the refusal names the field instead of leaving a primary-key error. The rest proves the six
/// seeded types and that the set is replaced whole.
/// </summary>
public sealed class DocumentChecklistTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Responsibilities = ["Una responsabilidad"];

    private readonly PostgresFixture _fixture;

    public DocumentChecklistTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_six_document_types_are_seeded_for_the_tenant()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var types = await client.GetFromJsonAsync<List<TypeBody>>("/api/v1/document-types", Json, CancellationToken.None);

        Assert.Equal(6, types!.Count(type => type.Builtin));
        Assert.Contains(types!, type => type.Key == "identification");
        Assert.Contains(types!, type => type.Key == "background_check");
    }

    [Fact]
    public async Task Repeating_a_type_in_the_same_checklist_is_a_validation_refusal()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var template = await TemplateAsync(client, "DOCCK");
        var types = await client.GetFromJsonAsync<List<TypeBody>>("/api/v1/document-types", Json, CancellationToken.None);
        var identification = types!.Single(type => type.Key == "identification").Id;

        var refused = await client.PutAsJsonAsync(
            $"/api/v1/job-templates/{template}/documents",
            new
            {
                documents = new object[]
                {
                    new { documentTypeId = identification, required = true },
                    new { documentTypeId = identification, required = false },
                },
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("documents", body.Field);
    }

    [Fact]
    public async Task The_checklist_is_replaced_whole_and_keeps_the_required_flag()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var template = await TemplateAsync(client, "DOCSET");
        var types = await client.GetFromJsonAsync<List<TypeBody>>("/api/v1/document-types", Json, CancellationToken.None);

        var first = await client.PutAsJsonAsync(
            $"/api/v1/job-templates/{template}/documents",
            new
            {
                documents = new object[]
                {
                    new { documentTypeId = types!.Single(type => type.Key == "identification").Id, required = true },
                    new { documentTypeId = types!.Single(type => type.Key == "other").Id, required = false },
                },
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var set = await first.Content.ReadFromJsonAsync<List<SetBody>>(Json, CancellationToken.None);
        Assert.Equal(2, set!.Count);
        Assert.False(set.Single(item => item.Key == "other").Required);

        // Replacing with a single type retires the other one, it does not add to it.
        var second = await client.PutAsJsonAsync(
            $"/api/v1/job-templates/{template}/documents",
            new
            {
                documents = new object[]
                {
                    new { documentTypeId = types!.Single(type => type.Key == "degree").Id, required = true },
                },
            },
            CancellationToken.None);

        var after = await second.Content.ReadFromJsonAsync<List<SetBody>>(Json, CancellationToken.None);
        var only = Assert.Single(after!);
        Assert.Equal("degree", only.Key);
        Assert.True(only.Required);
    }

    [Fact]
    public async Task An_unknown_document_type_is_a_not_found_with_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var template = await TemplateAsync(client, "DOC404");

        var refused = await client.PutAsJsonAsync(
            $"/api/v1/job-templates/{template}/documents",
            new { documents = new object[] { new { documentTypeId = Guid.CreateVersion7(), required = true } } },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("documents", body!.Field);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"doc-{Guid.NewGuid():N}"[..14] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<Guid> TemplateAsync(HttpClient client, string code)
    {
        var unit = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code = $"{code}-U", name = $"Unidad {code}" }, CancellationToken.None);
        unit.EnsureSuccessStatusCode();
        var unitId = (await unit.Content.ReadFromJsonAsync<UnitBody>(Json, CancellationToken.None))!.Id;

        var position = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"{code}-P", title = $"Puesto {code}", unitId, singleHeadcount = false },
            CancellationToken.None);
        position.EnsureSuccessStatusCode();
        var positionId = (await position.Content.ReadFromJsonAsync<PositionBody>(Json, CancellationToken.None))!.Id;

        var template = await client.PostAsJsonAsync(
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

        template.EnsureSuccessStatusCode();
        return (await template.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None))!.Id;
    }

    private sealed record TypeBody(Guid Id, string Key, string Name, bool Builtin, bool Active);

    private sealed record SetBody(Guid DocumentTypeId, string Key, string Name, bool Required);

    private sealed record UnitBody(Guid Id);

    private sealed record PositionBody(Guid Id);

    private sealed record TemplateBody(Guid Id);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}

