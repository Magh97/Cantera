using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Vacancies;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-009. Two organizations of one tenant do not share their reads or their writes: requests,
/// vacancies, the vacancy pipeline and the reports stay inside the membership, and neither the
/// request nor the vacancy creation reaches a unit of the other organization.
/// </summary>
public sealed class OrganizationIsolationTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly string[] OneResponsibility = ["Atender la operación"];

    private readonly PostgresFixture _fixture;

    public OrganizationIsolationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_member_reads_only_its_own_organization()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var firstOrganization = await CreateOrganizationAsync($"iso-a-{suffix}");
        var secondOrganization = await CreateOrganizationAsync($"iso-b-{suffix}");

        var firstUnit = await UnitAsync(admin, $"iso-a-{suffix}", firstOrganization.Id);
        var secondUnit = await UnitAsync(admin, $"iso-b-{suffix}", secondOrganization.Id);
        var firstPosition = await PositionAsync(admin, $"iso-a-{suffix}", firstUnit);
        var secondPosition = await PositionAsync(admin, $"iso-b-{suffix}", secondUnit);
        var firstTemplate = await TemplateAsync(admin, $"iso-a-{suffix}", firstPosition);
        var secondTemplate = await TemplateAsync(admin, $"iso-b-{suffix}", secondPosition);

        var firstRequest = await RequestAsync(admin, firstPosition, firstTemplate);
        var secondRequest = await RequestAsync(admin, secondPosition, secondTemplate);

        var firstVacancy = await VacancyAsync(
            firstRequest.Id, firstTemplate, firstUnit, firstPosition, $"iso-a-{suffix}");
        var secondVacancy = await VacancyAsync(
            secondRequest.Id, secondTemplate, secondUnit, secondPosition, $"iso-b-{suffix}");

        var firstUser = await _fixture.CreateUserAsync($"iso-a-{suffix}@login.test", Password, RoleKeys.Requester);
        var secondUser = await _fixture.CreateUserAsync($"iso-b-{suffix}@login.test", Password, RoleKeys.Requester);
        var firstRecruiter = await _fixture.CreateUserAsync(
            $"iso-a-rec-{suffix}@login.test", Password, RoleKeys.Recruiter);
        await AddMembershipAsync(firstOrganization.Id, firstUser.Id, RoleKeys.Requester);
        await AddMembershipAsync(secondOrganization.Id, secondUser.Id, RoleKeys.Requester);
        await AddMembershipAsync(firstOrganization.Id, firstRecruiter.Id, RoleKeys.Recruiter);

        using var firstClient = await SignedInAsync(factory, firstUser.Email);
        var firstList = await firstClient.GetFromJsonAsync<List<RequestEnvelope>>(
            "/api/v1/requests", CancellationToken.None);

        Assert.NotNull(firstList);
        Assert.Contains(firstList, row => row.Request.Id == firstRequest.Id);
        Assert.DoesNotContain(firstList, row => row.Request.Id == secondRequest.Id);

        var other = await firstClient.GetAsync($"/api/v1/requests/{secondRequest.Id}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);

        using var secondClient = await SignedInAsync(factory, secondUser.Email);
        var secondList = await secondClient.GetFromJsonAsync<List<RequestEnvelope>>(
            "/api/v1/requests", CancellationToken.None);

        Assert.NotNull(secondList);
        Assert.Contains(secondList, row => row.Request.Id == secondRequest.Id);
        Assert.DoesNotContain(secondList, row => row.Request.Id == firstRequest.Id);

        var firstVacancies = await firstClient.GetFromJsonAsync<List<VacancyItem>>(
            "/api/v1/vacancies", CancellationToken.None);

        Assert.NotNull(firstVacancies);
        Assert.Contains(firstVacancies, row => row.Id == firstVacancy);
        Assert.DoesNotContain(firstVacancies, row => row.Id == secondVacancy);

        var foreignVacancy = await firstClient.GetAsync(
            $"/api/v1/vacancies/{secondVacancy}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreignVacancy.StatusCode);

        var foreignTimeline = await firstClient.GetAsync(
            $"/api/v1/requests/{secondRequest.Id}/timeline", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreignTimeline.StatusCode);

        var ownVacancy = await firstClient.GetAsync(
            $"/api/v1/vacancies/{firstVacancy}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, ownVacancy.StatusCode);

        var foreignPipeline = await firstClient.GetAsync(
            $"/api/v1/vacancies/{secondVacancy}/pipeline", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreignPipeline.StatusCode);

        var ownPipeline = await firstClient.GetAsync(
            $"/api/v1/vacancies/{firstVacancy}/pipeline", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, ownPipeline.StatusCode);

        var foreignFinalists = await firstClient.GetAsync(
            $"/api/v1/vacancies/{secondVacancy}/finalists", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreignFinalists.StatusCode);

        var foreignRequest = await firstClient.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = secondPosition,
            templateId = secondTemplate,
            headcount = 1,
            justification = "Intento de abrir una plaza de otra organización",
            budgetMonthly = "30000.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreignRequest.StatusCode);

        using var firstRecruiterClient = await SignedInAsync(factory, firstRecruiter.Email);
        var foreignVacancyWrite = await firstRecruiterClient.PostAsJsonAsync(
            "/api/v1/vacancies", new { requestId = secondRequest.Id }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreignVacancyWrite.StatusCode);

        await EmployeeAsync(firstUnit, firstPosition, $"iso-a-{suffix}");
        await EmployeeAsync(secondUnit, secondPosition, $"iso-b-{suffix}");

        var firstTerminations = await firstClient.GetFromJsonAsync<TerminationBody>(
            "/api/v1/reports/terminations", CancellationToken.None);

        Assert.NotNull(firstTerminations);
        Assert.Contains(firstTerminations.Units, row => row.UnitId == firstUnit);
        Assert.DoesNotContain(firstTerminations.Units, row => row.UnitId == secondUnit);

        var secondTerminations = await secondClient.GetFromJsonAsync<TerminationBody>(
            "/api/v1/reports/terminations", CancellationToken.None);

        Assert.NotNull(secondTerminations);
        Assert.DoesNotContain(secondTerminations.Units, row => row.UnitId == firstUnit);
    }

    private async Task<Guid> VacancyAsync(
        Guid requestId, Guid templateId, Guid unitId, Guid positionId, string code)
    {
        var vacancy = new Vacancy
        {
            TenantId = _fixture.Login.Id,
            RequestId = requestId,
            TemplateId = templateId,
            TemplateVersion = 1,
            TemplateSnapshot = new VacancySnapshot(
                $"Puesto {code}", "Cubrir la plaza", "Descripción del puesto", 15000m, 24000m, 1,
                OneResponsibility, [], [], $"Puesto {code}", $"Unidad {code}"),
            UnitId = unitId,
            PositionId = positionId,
            Openings = 1,
            Visibility = VacancyVisibility.External,
            Status = VacancyStatus.Open,
        };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return vacancy.Id;
    }

    private async Task<Guid> EmployeeAsync(Guid unitId, Guid positionId, string number)
    {
        var employee = new Employee
        {
            TenantId = _fixture.Login.Id,
            EmployeeNumber = number,
            FullName = $"Empleado {number}",
            PositionId = positionId,
            UnitId = unitId,
            HireDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-2)),
            Status = EmployeeStatus.Terminated,
            TerminationKind = TerminationKind.Voluntary,
            TerminationDate = DateOnly.FromDateTime(DateTime.UtcNow),
            TerminationReason = "Renuncia",
        };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return employee.Id;
    }

    private async Task<Organization> CreateOrganizationAsync(string code)
    {
        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = code,
            Name = code,
            LegalName = $"{code}, S.A. de C.V.",
            Kind = OrganizationKinds.Client,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return organization;
    }

    private async Task AddMembershipAsync(Guid organizationId, Guid userId, string roleKey)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var role = await db.Roles.SingleAsync(candidate => candidate.Key == roleKey);
        db.OrganizationMemberships.Add(new OrganizationMembership
        {
            TenantId = _fixture.Login.Id,
            OrganizationId = organizationId,
            UserId = userId,
            RoleId = role.Id,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static async Task<Guid> UnitAsync(HttpClient client, string code, Guid organizationId)
    {
        var created = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code, name = $"Unidad {code}", kind = "department" }, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        var unit = await created.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None);

        var updated = await client.PatchAsJsonAsync(
            $"/api/v1/org-units/{unit!.Id}", new { organizationId }, CancellationToken.None);
        updated.EnsureSuccessStatusCode();
        return unit.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId)
    {
        var created = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code, title = $"Puesto {code}", unitId, singleHeadcount = false },
            CancellationToken.None);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> TemplateAsync(HttpClient client, string name, Guid positionId)
    {
        var created = await client.PostAsJsonAsync("/api/v1/job-templates", new
        {
            name = $"Plantilla {name}",
            purpose = "Cubrir la plaza",
            description = "Descripción del puesto",
            positionId,
            salaryMin = "15000.0000",
            salaryMax = "24000.0000",
            responsibilities = OneResponsibility,
            skills = Array.Empty<object>(),
        }, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<RequestItem> RequestAsync(HttpClient client, Guid positionId, Guid templateId)
    {
        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId,
            templateId,
            headcount = 1,
            justification = "Crecimiento de la operación para el siguiente trimestre",
            budgetMonthly = "30000.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<RequestItem>(CancellationToken.None))!;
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

    private sealed record RequestItem(Guid Id);

    private sealed record RequestEnvelope(RequestBody Request);

    private sealed record RequestBody(Guid Id);

    private sealed record VacancyItem(Guid Id);

    private sealed record TerminationBody(int Total, List<TerminationUnit> Units);

    private sealed record TerminationUnit(Guid UnitId, string UnitName, int Total);

    private sealed record TokenBody(string AccessToken);
}
