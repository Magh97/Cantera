using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-047. A request is submitted now or scheduled: a future date keeps it a draft with the instant
/// stored, a past date answers 422, cancelling returns it to a plain draft, and a scheduled request
/// cannot be decided because it is not pending.
/// </summary>
public sealed class ScheduledRequestTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private readonly PostgresFixture _fixture;

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    public ScheduledRequestTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_future_send_keeps_the_draft_and_a_past_one_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var setup = await SetupAsync(admin);
        var sendAt = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(3), TimeSpan.Zero);

        var request = await Created<RequestBody>(admin, "/api/v1/requests", NewRequest(setup));
        var scheduled = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/submit",
            new { sendAt },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, scheduled.StatusCode);
        var body = await Body(scheduled);
        Assert.Equal("draft", body.Status);
        Assert.Equal(sendAt, body.ScheduledAt);

        var decision = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, decision.StatusCode);

        var cancelled = await admin.DeleteAsync(
            $"/api/v1/requests/{request.Id}/schedule", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Null((await Body(cancelled)).ScheduledAt);

        var past = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/submit",
            new { sendAt = DateTimeOffset.UtcNow.AddDays(-1) },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, past.StatusCode);
        Assert.Equal("sendAt", (await Error(past)).Field);

        var now = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/submit", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, now.StatusCode);
        var sent = await Body(now);
        Assert.Equal("pending_approval", sent.Status);
        Assert.Null(sent.ScheduledAt);
    }

    [Fact]
    public async Task Cancelling_without_a_schedule_is_a_state_conflict()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var setup = await SetupAsync(admin);
        var request = await Created<RequestBody>(admin, "/api/v1/requests", NewRequest(setup));

        var response = await admin.DeleteAsync(
            $"/api/v1/requests/{request.Id}/schedule", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private static object NewRequest(Setup setup) => new
    {
        kind = "new",
        positionId = setup.PositionId,
        templateId = setup.TemplateId,
        headcount = 1,
        targetStartDate = "2027-02-01",
        justification = Justification,
        budgetMonthly = "36000.0000",
        fundingSource = "Presupuesto de operación",
    };

    private static async Task<Setup> SetupAsync(HttpClient admin)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"SC-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"SC-{suffix}-P",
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

        return new Setup(unit.Id, position.Id, template.Id);
    }

    private static async Task<RequestBody> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None))!;

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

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

    private sealed record Setup(Guid UnitId, Guid PositionId, Guid TemplateId);

    private sealed record IdBody(Guid Id);

    private sealed record RequestBody(Guid Id, string Status, DateTimeOffset? ScheduledAt);

    private sealed record ErrorBody(string Code, string? Field);

    private sealed record TokenBody(string AccessToken);
}
