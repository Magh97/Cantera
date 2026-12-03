using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-038. The criterion is the freeze: a vacancy keeps the text it was created with, and revising the
/// template afterwards changes nothing inside it. The rest proves the three refusals — an unapproved
/// request, a retired template and a second vacancy for the same request — each with its own code.
/// </summary>
public sealed class VacancyEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly string[] OneResponsibility = ["Otra responsabilidad"];

    private readonly PostgresFixture _fixture;

    public VacancyEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Creating_a_vacancy_freezes_the_text_even_after_the_template_is_revised()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("freeze");

        var created = await client.PostAsJsonAsync(
            "/api/v1/vacancies", new { requestId = seed.RequestId }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var vacancy = await created.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None);
        Assert.NotNull(vacancy);
        Assert.Equal(1, vacancy.TemplateVersion);
        Assert.Equal(2, vacancy.Openings);
        Assert.Equal("open", vacancy.Status);
        Assert.Equal("external", vacancy.Visibility);
        Assert.Equal(seed.Template.Name, vacancy.Snapshot.Name);
        Assert.Contains(seed.DocumentName, vacancy.Snapshot.Documents, StringComparer.Ordinal);

        // Rewriting the template produces version 2 and retires version 1.
        var revised = await client.PatchAsJsonAsync(
            $"/api/v1/job-templates/{seed.Template.Id}",
            new
            {
                name = "Gerencia de cuentas clave (revisada)",
                purpose = "Otro propósito",
                description = "Otra descripción",
                positionId = seed.PositionId,
                salaryMin = "50000.0000",
                salaryMax = "70000.0000",
                responsibilities = OneResponsibility,
                skills = Array.Empty<object>(),
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stored = await db.Vacancies
            .AsNoTracking()
            .SingleAsync(candidate => candidate.RequestId == seed.RequestId);

        Assert.Equal(1, stored.TemplateVersion);
        Assert.Equal(seed.Template.Name, stored.TemplateSnapshot.Name);
        Assert.Equal(seed.Template.Description, stored.TemplateSnapshot.Description);
        Assert.Equal(42000m, stored.TemplateSnapshot.SalaryMin);
        Assert.Equal(seed.Template.Responsibilities, stored.TemplateSnapshot.Responsibilities);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_request_that_is_not_approved_cannot_become_a_vacancy()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("draft", status: RequestStatus.PendingApproval);

        var refused = await client.PostAsJsonAsync(
            "/api/v1/vacancies", new { requestId = seed.RequestId }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("REQUEST_STATE_INVALID", body!.Code);
        Assert.Equal("status", body.Field);
    }

    [Fact]
    public async Task A_retired_template_leaves_the_request_without_one()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("retired");

        var revised = await client.PatchAsJsonAsync(
            $"/api/v1/job-templates/{seed.Template.Id}",
            new
            {
                name = "Gerencia de cuentas clave (revisada otra vez)",
                purpose = "Otro propósito",
                description = "Otra descripción",
                positionId = seed.PositionId,
                salaryMin = "50000.0000",
                salaryMax = "70000.0000",
                responsibilities = OneResponsibility,
                skills = Array.Empty<object>(),
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);

        var refused = await client.PostAsJsonAsync(
            "/api/v1/vacancies", new { requestId = seed.RequestId }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VACANCY_TEMPLATE_REQUIRED", body!.Code);
    }

    [Fact]
    public async Task A_request_produces_one_vacancy()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("once");

        var first = await client.PostAsJsonAsync(
            "/api/v1/vacancies", new { requestId = seed.RequestId }, CancellationToken.None);
        first.EnsureSuccessStatusCode();

        var second = await client.PostAsJsonAsync(
            "/api/v1/vacancies", new { requestId = seed.RequestId }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var body = await second.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("REQUEST_ALREADY_CONVERTED", body!.Code);
    }

    [Fact]
    public async Task A_channel_is_selected_with_the_template_that_renders_it()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("chan");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var (channelId, templateId) = await PublicationTemplateAsync(client, seed.Suffix);

        var selected = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/channels",
            new { channelId, publicationTemplateId = templateId },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, selected.StatusCode);

        var body = await selected.Content.ReadFromJsonAsync<SelectionBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal(vacancyId, body.VacancyId);
        Assert.Equal(channelId, body.ChannelId);
        Assert.False(string.IsNullOrWhiteSpace(body.ChannelName));
        Assert.Equal(templateId, body.PublicationTemplateId);
        Assert.False(string.IsNullOrWhiteSpace(body.PublicationTemplateName));
    }

    [Fact]
    public async Task The_same_channel_twice_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("dup");
        var vacancyId = await VacancyAsync(client, seed.RequestId);
        var (channelId, templateId) = await PublicationTemplateAsync(client, seed.Suffix);

        var first = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/channels",
            new { channelId, publicationTemplateId = templateId },
            CancellationToken.None);
        first.EnsureSuccessStatusCode();

        var second = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/channels",
            new { channelId, publicationTemplateId = templateId },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, second.StatusCode);

        var body = await second.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("channelId", body.Field);
    }

    [Fact]
    public async Task A_template_from_another_channel_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("mix");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var (firstChannel, _) = await PublicationTemplateAsync(client, $"{seed.Suffix}a", channelIndex: 0);
        var (_, otherTemplate) = await PublicationTemplateAsync(client, $"{seed.Suffix}b", channelIndex: 1);

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/channels",
            new { channelId = firstChannel, publicationTemplateId = otherTemplate },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("publicationTemplateId", body.Field);
    }

    private static async Task<Guid> VacancyAsync(HttpClient client, Guid requestId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/vacancies", new { requestId }, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"vacancy: {response.StatusCode} {body}");

        return (await response.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Id;
    }

    /// <summary>A channel of the catalogue with a fresh template, so tests do not collide with each other.</summary>
    private static async Task<(Guid ChannelId, Guid TemplateId)> PublicationTemplateAsync(
        HttpClient client, string suffix, int channelIndex = 0)
    {
        var channels = await client.GetFromJsonAsync<List<ChannelBody>>("/api/v1/publication-channels", CancellationToken.None);
        var channel = channels!.Where(candidate => candidate.Active).ElementAt(channelIndex);

        var created = await client.PostAsJsonAsync("/api/v1/publication-templates", new
        {
            channelId = channel.Id,
            name = $"Anuncio {suffix}",
            titlePattern = "{puesto}",
            bodyTemplate = "{descripcion}",
            characterLimit = 1300,
        }, CancellationToken.None);

        var body = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, $"template: {created.StatusCode} {body}");

        return (channel.Id, (await created.Content.ReadFromJsonAsync<TemplateBody>(CancellationToken.None))!.Id);
    }

    [Fact]
    public async Task A_publication_renders_the_vacancy_and_records_where_it_lives()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("pub");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var (channelId, _) = await SelectedChannelAsync(
            client, vacancyId, seed.Suffix, "Buscamos {puesto} en {unidad}. Banda: {banda}.");

        var recorded = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/publications",
            new { channelId, url = "https://example.test/anuncio/1", cost = "1250.0000" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);

        var body = await recorded.Content.ReadFromJsonAsync<PublicationBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal("published", body.Status);
        Assert.Equal("https://example.test/anuncio/1", body.Url);
        Assert.Contains($"Puesto {seed.Suffix}", body.Title, StringComparison.Ordinal);
        Assert.Contains("$42,000.00", body.Body, StringComparison.Ordinal);
        Assert.True(body.Length > 0);
    }

    [Fact]
    public async Task A_placeholder_the_vacancy_cannot_fill_saves_nothing()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("unk");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var (channelId, _) = await SelectedChannelAsync(
            client, vacancyId, seed.Suffix, "Buscamos {puesto}. Sueldo pretendido: {sueldo}.");

        var before = await PublicationsAsync(vacancyId);

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/publications",
            new { channelId, url = "https://example.test/anuncio/2" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TEMPLATE_PLACEHOLDER_UNKNOWN", body!.Code);
        Assert.Equal("sueldo", body.Field);

        // The contract promises no partial text is stored, and no record either.
        Assert.Equal(before, await PublicationsAsync(vacancyId));
    }

    [Fact]
    public async Task A_text_over_the_channel_limit_saves_nothing()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("descripcionlarga");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var (channelId, _) = await SelectedChannelAsync(
            client,
            vacancyId,
            seed.Suffix,
            "{puesto}",
            characterLimit: 20,
            samplePuesto: "Corto");

        var before = await PublicationsAsync(vacancyId);

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/publications",
            new { channelId, url = "https://example.test/anuncio/3" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("PUBLICATION_TOO_LONG", body!.Code);
        Assert.Equal(before, await PublicationsAsync(vacancyId));
    }

    [Fact]
    public async Task Published_without_an_address_is_refused_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("url");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var (channelId, _) = await SelectedChannelAsync(client, vacancyId, seed.Suffix, "Buscamos {puesto}.");

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/publications",
            new { channelId, url = "   " },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("url", body.Field);
    }

    [Fact]
    public async Task A_channel_that_was_not_selected_cannot_be_published()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("nosel");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var channels = await client.GetFromJsonAsync<List<ChannelBody>>("/api/v1/publication-channels", CancellationToken.None);

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/publications",
            new { channelId = channels!.First(candidate => candidate.Active).Id, url = "https://example.test/anuncio/4" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("channelId", (await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Field);
    }

    private static async Task<(Guid ChannelId, Guid TemplateId)> SelectedChannelAsync(
        HttpClient client,
        Guid vacancyId,
        string suffix,
        string bodyTemplate,
        int characterLimit = 1300,
        string samplePuesto = "Puesto de ejemplo")
    {
        var (channelId, templateId) = await PublicationTemplateWithAsync(
            client, suffix, bodyTemplate, characterLimit, samplePuesto);

        var selected = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/channels",
            new { channelId, publicationTemplateId = templateId },
            CancellationToken.None);

        var text = await selected.Content.ReadAsStringAsync();
        Assert.True(selected.IsSuccessStatusCode, $"selection: {selected.StatusCode} {text}");

        return (channelId, templateId);
    }

    private static async Task<(Guid ChannelId, Guid TemplateId)> PublicationTemplateWithAsync(
        HttpClient client, string suffix, string bodyTemplate, int characterLimit, string samplePuesto)
    {
        var channels = await client.GetFromJsonAsync<List<ChannelBody>>("/api/v1/publication-channels", CancellationToken.None);
        var channel = channels!.Where(candidate => candidate.Active).ElementAt(Math.Abs(suffix.GetHashCode(StringComparison.Ordinal)) % 4);

        var created = await client.PostAsJsonAsync("/api/v1/publication-templates", new
        {
            channelId = channel.Id,
            name = $"Anuncio {suffix}",
            titlePattern = "{puesto}",
            bodyTemplate,
            characterLimit,
            sampleValues = new Dictionary<string, string>
            {
                ["puesto"] = samplePuesto,
                ["unidad"] = "U",
            },
        }, CancellationToken.None);

        var text = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, $"template: {created.StatusCode} {text}");

        return (channel.Id, (await created.Content.ReadFromJsonAsync<TemplateBody>(CancellationToken.None))!.Id);
    }

    private async Task<int> PublicationsAsync(Guid vacancyId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var count = await db.PublicationRecords
            .AsNoTracking()
            .CountAsync(record => db.VacancyChannels
                .Any(channel => channel.Id == record.VacancyChannelId && channel.VacancyId == vacancyId));

        await transaction.CommitAsync();
        return count;
    }

    [Fact]
    public async Task A_vacancy_pauses_and_resumes()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("pause");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var paused = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/pause", new { action = "pause" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        Assert.Equal("paused", (await paused.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Status);

        var resumed = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/pause", new { action = "resume" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.Equal("open", (await resumed.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task Closing_as_filled_needs_every_place_taken()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("filled");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var early = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/close", new { outcome = "filled" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        var body = await early.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VACANCY_STATE_INVALID", body!.Code);
        Assert.Equal("openings", body.Field);

        var edited = await client.PatchAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}", new { openings = 0 }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);

        var closed = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/close", new { outcome = "filled" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal("closed_filled", (await closed.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task Closing_as_abandoned_needs_a_reason_and_keeps_it()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("abandon");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var withoutReason = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/close", new { outcome = "abandoned" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, withoutReason.StatusCode);
        Assert.Equal(
            "reason",
            (await withoutReason.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Field);

        var closed = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/close",
            new { outcome = "abandoned", reason = "El cliente congeló la contratación hasta el próximo año" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal(
            "closed_abandoned",
            (await closed.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task Visibility_is_edited_while_the_vacancy_is_open_and_not_after_it_closes()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("visib");
        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var internalOnly = await client.PatchAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}", new { visibility = "internal" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, internalOnly.StatusCode);
        Assert.Equal("internal", (await internalOnly.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Visibility);

        (await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/close",
            new { outcome = "abandoned", reason = "Se cubrió por promoción interna" },
            CancellationToken.None)).EnsureSuccessStatusCode();

        var refused = await client.PatchAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}", new { visibility = "external" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    }

    [Fact]
    public async Task Converting_a_request_twice_leaves_one_vacancy()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("convert");

        var first = await client.PostAsJsonAsync(
            $"/api/v1/requests/{seed.RequestId}/vacancy", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.PostAsJsonAsync(
            $"/api/v1/requests/{seed.RequestId}/vacancy", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(
            "REQUEST_ALREADY_CONVERTED",
            (await second.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var count = await db.Vacancies.CountAsync(vacancy => vacancy.RequestId == seed.RequestId);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Closing_the_vacancy_as_filled_fills_the_request()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("fill");

        var vacancyId = await VacancyAsync(client, seed.RequestId);

        (await client.PatchAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}", new { openings = 0 }, CancellationToken.None)).EnsureSuccessStatusCode();

        var closed = await client.PostAsJsonAsync(
            $"/api/v1/vacancies/{vacancyId}/close", new { outcome = "filled" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal("closed_filled", (await closed.Content.ReadFromJsonAsync<VacancyBody>(CancellationToken.None))!.Status);

        var request = await client.GetFromJsonAsync<RequestStateBody>(
            $"/api/v1/requests/{seed.RequestId}", CancellationToken.None);

        Assert.Equal("filled", request!.Request.Status);
    }

    [Fact]
    public async Task A_request_that_became_a_vacancy_cannot_be_cancelled()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("cannot");

        await VacancyAsync(client, seed.RequestId);

        var administratorEmail = $"adm-{Guid.NewGuid():N}"[..18] + "@login.test";
        await _fixture.CreateUserAsync(administratorEmail, Password, RoleKeys.Administrator);
        var administrator = factory.CreateClient();
        administrator.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(administrator, administratorEmail));

        var refused = await administrator.PostAsJsonAsync(
            $"/api/v1/requests/{seed.RequestId}/cancel",
            new { reason = "Ya no la necesitamos" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("REQUEST_STATE_INVALID", body!.Code);
        Assert.Contains("vacancy", body.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_request_that_became_a_vacancy_says_which_one()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var seed = await SeedAsync("link");

        var before = await client.GetFromJsonAsync<RequestDetailBody>(
            $"/api/v1/requests/{seed.RequestId}", CancellationToken.None);
        Assert.Null(before!.VacancyId);

        var vacancyId = await VacancyAsync(client, seed.RequestId);

        var after = await client.GetFromJsonAsync<RequestDetailBody>(
            $"/api/v1/requests/{seed.RequestId}", CancellationToken.None);
        Assert.Equal(vacancyId, after!.VacancyId);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"vac-{Guid.NewGuid():N}"[..18] + "@login.test";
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

    private async Task<Seed> SeedAsync(string prefix, RequestStatus status = RequestStatus.Approved)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            Code = $"VN-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"VN-{prefix}-P-{Guid.NewGuid():N}"[..20],
            Title = $"Puesto {prefix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Gerencia de cuentas clave {prefix}",
            Purpose = "Sostener las cuentas del corredor norte",
            Description = "Responsable de la relación con las cuentas de mayor facturación.",
            SalaryMin = 42000m,
            SalaryMax = 58000m,
            Version = 1,
        };
        template.Responsibilities.Add(new JobTemplateResponsibility
        {
            TenantId = _fixture.Login.Id,
            TemplateId = template.Id,
            Position = 1,
            Text = "Plan anual de cuenta",
        });

        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        var documentType = await db.DocumentTypes.FirstAsync(type => type.Active);
        db.JobTemplateDocuments.Add(new JobTemplateDocument
        {
            TenantId = _fixture.Login.Id,
            TemplateId = template.Id,
            DocumentTypeId = documentType.Id,
        });

        var requester = await db.UserAccounts.FirstAsync();

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 2,
            Justification = "La gerencia quedó vacante y sostiene las cuentas del corredor norte del país.",
            BudgetMonthly = 52000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = requester.Id,
            Status = status,
        };

        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(
            request.Id,
            position.Id,
            new TemplateSeed(template.Id, template.Name, template.Description, ["Plan anual de cuenta"]),
            documentType.Name,
            prefix);
    }

    private sealed record TemplateSeed(
        Guid Id, string Name, string Description, IReadOnlyList<string> Responsibilities);

    private sealed record Seed(
        Guid RequestId, Guid PositionId, TemplateSeed Template, string DocumentName, string Suffix);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record SnapshotBody(string Name, string Description, List<string> Documents);

    private sealed record ChannelBody(Guid Id, string Key, string Name, bool Active);

    private sealed record SelectionBody(
        Guid Id,
        Guid VacancyId,
        Guid ChannelId,
        string ChannelKey,
        string ChannelName,
        Guid PublicationTemplateId,
        string PublicationTemplateName);

    private sealed record TemplateBody(Guid Id, Guid ChannelId, string Name);

    private sealed record PublicationBody(
        Guid Id,
        Guid VacancyId,
        Guid ChannelId,
        string ChannelName,
        string? Url,
        string Status,
        decimal Cost,
        string Title,
        string Body,
        int Length);

    private sealed record RequestStateBody(RequestState Request);

    private sealed record RequestDetailBody(RequestState Request, Guid? VacancyId);

    private sealed record RequestState(Guid Id, string Status);

    private sealed record VacancyBody(
        Guid Id,
        Guid RequestId,
        int TemplateVersion,
        short Openings,
        string Status,
        string Visibility,
        SnapshotBody Snapshot);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
