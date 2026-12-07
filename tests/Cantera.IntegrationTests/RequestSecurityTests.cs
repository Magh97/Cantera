using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-054. An account without a role cannot raise a request nor read the approver catalogue, and one
/// tenant reads none of the requests of another.
/// </summary>
public sealed class RequestSecurityTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public RequestSecurityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_user_without_roles_cannot_raise_a_request_or_read_the_catalogue()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"no-role-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password);
        using var client = await SignedInAsync(factory, email);

        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            templateId = Guid.NewGuid(),
            headcount = 1,
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);

        var catalogue = await client.GetAsync("/api/v1/request-approvers", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, catalogue.StatusCode);
    }

    [Fact]
    public async Task Another_tenant_reads_no_request()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var setup = await SetupAsync(admin);

        var request = await Created<IdBody>(admin, "/api/v1/requests", new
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

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        Assert.False(await db.HeadcountRequests.AnyAsync(row => row.Id == request.Id));
        Assert.Equal(0, await db.RequestApprovals.CountAsync(row => row.RequestId == request.Id));

        await transaction.CommitAsync();
    }

    private static async Task<Setup> SetupAsync(HttpClient admin)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"SR-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"SR-{suffix}-P",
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

    private sealed record TokenBody(string AccessToken);
}
