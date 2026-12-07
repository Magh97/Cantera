using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Org;
using Cantera.Infrastructure.Persistence;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-091. The organization's working calendar: empty until RH captures its holidays, replaced whole,
/// one date each, and only RH or Administration edit it.
/// </summary>
public sealed class BusinessCalendarTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public BusinessCalendarTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_holidays_are_replaced_whole_and_duplicates_are_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var organizationId = await SeedOrganizationAsync();

        var empty = await admin.GetFromJsonAsync<CalendarBody>(
            $"/api/v1/organizations/{organizationId}/business-calendar", CancellationToken.None);
        Assert.Empty(empty!.Holidays);

        var saved = await admin.PutAsJsonAsync(
            $"/api/v1/organizations/{organizationId}/business-calendar",
            new
            {
                holidays = new[]
                {
                    new { date = "2026-12-25", name = "Navidad" },
                    new { date = "2027-01-01", name = "Año Nuevo" },
                },
            },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var calendar = await saved.Content.ReadFromJsonAsync<CalendarBody>(CancellationToken.None);
        Assert.Equal(2, calendar!.Holidays.Count);

        var duplicate = await admin.PutAsJsonAsync(
            $"/api/v1/organizations/{organizationId}/business-calendar",
            new
            {
                holidays = new[]
                {
                    new { date = "2026-12-25", name = "Navidad" },
                    new { date = "2026-12-25", name = "Otra" },
                },
            },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.StatusCode);

        var replaced = await admin.PutAsJsonAsync(
            $"/api/v1/organizations/{organizationId}/business-calendar",
            new { holidays = new[] { new { date = "2027-02-05", name = "Constitución" } } },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);

        var read = await admin.GetFromJsonAsync<CalendarBody>(
            $"/api/v1/organizations/{organizationId}/business-calendar", CancellationToken.None);
        var only = Assert.Single(read!.Holidays);
        Assert.Equal("2027-02-05", only.Date);

        await using var db = _fixture.CreateContext();
        await using var workingTransaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var working = new EfWorkingDays(db, tenant);

        Assert.Equal(1, await working.BetweenAsync(
            new DateOnly(2027, 2, 4),
            new DateOnly(2027, 2, 8),
            organizationId,
            CancellationToken.None));
    }

    [Fact]
    public async Task A_recruiter_cannot_edit_the_calendar()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var organizationId = await SeedOrganizationAsync();
        var email = $"calendar-recruiter-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var denied = await recruiter.PutAsJsonAsync(
            $"/api/v1/organizations/{organizationId}/business-calendar",
            new { holidays = Array.Empty<object>() },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private async Task<Guid> SeedOrganizationAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = $"CAL-{Guid.NewGuid():N}"[..12],
            Name = "Organización calendario",
            LegalName = "Organización calendario, S.A. de C.V.",
            Kind = OrganizationKinds.Internal,
        };

        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return organization.Id;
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

    private sealed record CalendarBody(Guid OrganizationId, List<HolidayBody> Holidays);

    private sealed record HolidayBody(string Date, string Name);

    private sealed record TokenBody(string AccessToken);
}
