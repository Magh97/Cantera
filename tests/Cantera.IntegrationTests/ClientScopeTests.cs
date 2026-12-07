using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-110. A client account belongs to one organization and sees only its requests, vacancies and
/// pipeline; another client's request is invisible and its vacancy answers 404.
/// </summary>
public sealed class ClientScopeTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public ClientScopeTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_client_does_not_see_another_organizations_request_or_vacancy()
    {
        var (requestId, vacancyId, unitBId, templateId, positionId) = await SeedAsync();
        var email = $"client-scope-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        var client = await _fixture.CreateUserAsync(email, Password, RoleKeys.Client);
        await AttachMembershipAsync(client.Id);

        using var factory = new CanteraApiFactory(_fixture);
        using var signed = await SignedInAsync(factory, email);

        var requests = await signed.GetFromJsonAsync<List<RequestRow>>(
            "/api/v1/requests", CancellationToken.None);
        Assert.DoesNotContain(requests!, row => row.Id == requestId);

        var vacancy = await signed.GetAsync($"/api/v1/vacancies/{vacancyId}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, vacancy.StatusCode);

        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var visible = await admin.GetAsync($"/api/v1/requests/{requestId}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);

        _ = unitBId;
        _ = templateId;
        _ = positionId;
    }

    private async Task AttachMembershipAsync(Guid userId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var role = await db.Roles.SingleAsync(row => row.Key == RoleKeys.Client);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = $"CSA-{suffix}",
            Name = $"Cliente propio {suffix}",
            LegalName = $"Cliente propio {suffix}, S.A. de C.V.",
            Kind = OrganizationKinds.Client,
        };
        db.Organizations.Add(organization);

        db.OrganizationMemberships.Add(new OrganizationMembership
        {
            TenantId = _fixture.Login.Id,
            OrganizationId = organization.Id,
            UserId = userId,
            RoleId = role.Id,
            CreatedAt = _fixture.Clock.UtcNow,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<(Guid RequestId, Guid VacancyId, Guid UnitId, Guid TemplateId, Guid PositionId)> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = $"CS-{suffix}",
            Name = $"Cliente {suffix}",
            LegalName = $"Cliente {suffix}, S.A. de C.V.",
            Kind = OrganizationKinds.Client,
        };
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            OrganizationId = organization.Id,
            Code = $"CS-{suffix}-U",
            Name = $"Unidad {suffix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"CS-{suffix}-P",
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = admin.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = VacancySnapshot.Empty,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (request.Id, vacancy.Id, unit.Id, template.Id, position.Id);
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

    private sealed record RequestRow(Guid Id);

    private sealed record TokenBody(string AccessToken);
}
