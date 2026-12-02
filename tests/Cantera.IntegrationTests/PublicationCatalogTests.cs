using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-019. The criterion: a rendered text over the limit returns PUBLICATION_TOO_LONG and nothing
/// is stored. The rest proves the seeded channels exist, a custom one can be added, and the
/// required fields a template declares are the ones its placeholders actually use.
/// </summary>
public sealed class PublicationCatalogTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] FieldsTitleBody = ["title", "body"];
    private static readonly string[] FieldsFull = ["title", "unit", "salary", "responsibilities"];
    private static readonly string[] FieldsTitleSalary = ["title", "salary"];

    private readonly PostgresFixture _fixture;

    public PublicationCatalogTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_four_channels_are_seeded_for_the_tenant()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var channels = await client.GetFromJsonAsync<List<ChannelBody>>("/api/v1/publication-channels", Json, CancellationToken.None);

        Assert.Equal(4, channels!.Count(channel => channel.Builtin));
        Assert.Contains(channels!, channel => channel.Key == "linkedin");
        Assert.Contains(channels!, channel => channel.Key == "other");
    }

    [Fact]
    public async Task A_custom_channel_is_added_and_a_repeated_key_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var created = await client.PostAsJsonAsync(
            "/api/v1/publication-channels", new { key = "bolsa-interna", name = "Bolsa interna" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var repeated = await client.PostAsJsonAsync(
            "/api/v1/publication-channels", new { key = "bolsa-interna", name = "Otra" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repeated.StatusCode);
    }

    [Fact]
    public async Task A_template_that_renders_over_the_limit_is_refused_and_nothing_is_stored()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var channel = await ChannelAsync(client, "linkedin");

        var before = (await client.GetFromJsonAsync<List<TemplateBody>>("/api/v1/publication-templates", Json, CancellationToken.None))!.Count;

        var refused = await client.PostAsJsonAsync(
            "/api/v1/publication-templates",
            new
            {
                channelId = channel,
                name = "Demasiado largo",
                titlePattern = "Vacante: {title}",
                bodyTemplate = "{body}",
                characterLimit = 120,
                requiredFields = FieldsTitleBody,
                sampleValues = new Dictionary<string, string>
                {
                    ["title"] = "Analista de almacén",
                    ["body"] = new string('x', 200),
                },
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("PUBLICATION_TOO_LONG", body!.Code);
        Assert.Equal("bodyTemplate", body.Field);

        var after = (await client.GetFromJsonAsync<List<TemplateBody>>("/api/v1/publication-templates", Json, CancellationToken.None))!.Count;
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task A_template_within_the_limit_is_stored_with_its_sample_and_its_channel_key()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var channel = await ChannelAsync(client, "indeed");

        var created = await client.PostAsJsonAsync(
            "/api/v1/publication-templates",
            new
            {
                channelId = channel,
                name = "Vacante operativa",
                titlePattern = "{title} · {unit}",
                bodyTemplate = "Sueldo: {salary}\n{responsibilities}",
                characterLimit = 400,
                requiredFields = FieldsFull,
                sampleValues = new Dictionary<string, string>
                {
                    ["title"] = "Operador de almacén",
                    ["unit"] = "Almacén",
                    ["salary"] = "$16,000 - $21,000",
                    ["responsibilities"] = "Verificar existencias",
                },
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None);
        Assert.Equal("indeed", body!.ChannelKey);
        Assert.Contains("{title}", body.RawText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_required_field_no_placeholder_uses_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var channel = await ChannelAsync(client, "facebook");

        var refused = await client.PostAsJsonAsync(
            "/api/v1/publication-templates",
            new
            {
                channelId = channel,
                name = "Campo fantasma",
                titlePattern = "{title}",
                bodyTemplate = "Texto fijo",
                characterLimit = 200,
                requiredFields = FieldsTitleSalary,
                sampleValues = new Dictionary<string, string> { ["title"] = "Algo" },
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("requiredFields", body!.Field);
        Assert.Contains("salary", body.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_template_is_edited_in_place_and_takes_the_new_limit()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var channel = await ChannelAsync(client, "other");

        var created = await client.PostAsJsonAsync(
            "/api/v1/publication-templates",
            new
            {
                channelId = channel,
                name = "Editable",
                titlePattern = "{title}",
                bodyTemplate = "{body}",
                characterLimit = 300,
                requiredFields = FieldsTitleBody,
                sampleValues = new Dictionary<string, string> { ["title"] = "T", ["body"] = "B" },
            },
            CancellationToken.None);

        var body = await created.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None);

        var updated = await client.PatchAsJsonAsync(
            $"/api/v1/publication-templates/{body!.Id}",
            new
            {
                channelId = channel,
                name = "Editable",
                titlePattern = "{title}",
                bodyTemplate = "{body}",
                characterLimit = 500,
                requiredFields = FieldsTitleBody,
                sampleValues = new Dictionary<string, string> { ["title"] = "T", ["body"] = "B" },
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = await updated.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None);
        Assert.Equal(body.Id, after!.Id);
        Assert.Equal(500, after.CharacterLimit);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"pub-{Guid.NewGuid():N}"[..14] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<Guid> ChannelAsync(HttpClient client, string key)
    {
        var channels = await client.GetFromJsonAsync<List<ChannelBody>>("/api/v1/publication-channels", Json, CancellationToken.None);
        return channels!.Single(channel => channel.Key == key).Id;
    }

    private sealed record ChannelBody(Guid Id, string Key, string Name, bool Builtin, bool Active);

    private sealed record TemplateBody(
        Guid Id,
        Guid ChannelId,
        string ChannelKey,
        string Name,
        string TitlePattern,
        string BodyTemplate,
        int CharacterLimit,
        List<string> RequiredFields,
        bool Active,
        string RawText);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}




