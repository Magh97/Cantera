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
