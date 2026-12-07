using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-048. The scheduled pass sends the due draft through the same path as a manual submission,
/// stamps the instant it left and does not send it again on the next run. The autómata level records
/// itself as it does from the route.
/// </summary>
public sealed class ScheduledSendJobTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public ScheduledSendJobTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_job_sends_the_due_request_once_and_leaves_the_future_one()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var setup = await SetupAsync(admin);

        var sendAt = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(3), TimeSpan.Zero);
        var due = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "new",
            positionId = setup.PositionId,
            templateId = setup.TemplateId,
            headcount = 1,
            targetStartDate = "2027-02-01",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        var future = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "new",
            positionId = setup.PositionId,
            templateId = setup.TemplateId,
            headcount = 1,
            targetStartDate = "2027-02-01",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });

        await ScheduleAsync(admin, due.Id, sendAt);
        await ScheduleAsync(admin, future.Id, sendAt.AddDays(10));

        _fixture.Clock.UtcNow = sendAt.AddMinutes(5);

        using var provider = _fixture.BuildServices();
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(_fixture.Login.Id);
            var job = scope.ServiceProvider.GetRequiredService<ISendScheduledRequestsJob>();

            Assert.Equal(1, await job.RunAsync(CancellationToken.None));
            Assert.Equal(0, await job.RunAsync(CancellationToken.None));
        }

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var sent = await db.HeadcountRequests.AsNoTracking().SingleAsync(row => row.Id == due.Id);
        Assert.Equal(RequestStatus.PendingApproval, sent.Status);
        Assert.Equal(sendAt.AddMinutes(5), sent.SentAt);
        Assert.Null(sent.ScheduledAt);

        var still = await db.HeadcountRequests.AsNoTracking().SingleAsync(row => row.Id == future.Id);
        Assert.Equal(RequestStatus.Draft, still.Status);
        Assert.Null(still.SentAt);
        Assert.Equal(sendAt.AddDays(10), still.ScheduledAt);

        var automatic = await db.RequestApprovals.AsNoTracking()
            .Where(row => row.RequestId == due.Id)
            .ToListAsync();
        Assert.Single(automatic);
        Assert.Equal("automatic", automatic[0].RoleAtDecision);
        Assert.Null(automatic[0].ActorId);

        await transaction.CommitAsync();
    }

    private static async Task ScheduleAsync(HttpClient admin, Guid requestId, DateTimeOffset sendAt)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{requestId}/submit", new { sendAt }, CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"schedule: {response.StatusCode} {content}");
    }

    private static async Task<Setup> SetupAsync(HttpClient admin)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"JB-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"JB-{suffix}-P",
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

    private sealed record RequestBody(Guid Id);

    private sealed record TokenBody(string AccessToken);
}
