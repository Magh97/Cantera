using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-071. The signing appointment of one application: a single scheduled row, a reschedule that
/// supersedes it and keeps the history, a cancel that needs its reason, and a future instant with a
/// place when the meeting has one.
/// </summary>
public sealed class SigningAppointmentTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public SigningAppointmentTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_appointment_is_scheduled_moved_and_cancelled_with_its_history()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var applicationId = await SeedAsync();

        var scheduledAt = DateTimeOffset.UtcNow.AddDays(4);
        var scheduled = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{applicationId}/signing-appointments",
            new { scheduledAt, durationMin = 30, mode = "in_person", place = "Oficinas centrales" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, scheduled.StatusCode);
        var first = await scheduled.Content.ReadFromJsonAsync<AppointmentBody>(CancellationToken.None);
        Assert.Equal("scheduled", first!.Status);

        var again = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{applicationId}/signing-appointments",
            new { scheduledAt = scheduledAt.AddDays(1), durationMin = 30, mode = "in_person", place = "Oficinas centrales" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var moved = await admin.PostAsJsonAsync(
            $"/api/v1/signing-appointments/{first.Id}/reschedule",
            new
            {
                scheduledAt = scheduledAt.AddDays(2),
                durationMin = 45,
                mode = "video",
                place = "https://meet.example.test/firma",
                reason = "El candidato pidió mover la firma.",
            },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var second = await moved.Content.ReadFromJsonAsync<AppointmentBody>(CancellationToken.None);
        Assert.Equal("scheduled", second!.Status);

        var shortReason = await admin.PostAsJsonAsync(
            $"/api/v1/signing-appointments/{second.Id}/cancel",
            new { reason = "corto" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortReason.StatusCode);

        var cancelled = await admin.PostAsJsonAsync(
            $"/api/v1/signing-appointments/{second.Id}/cancel",
            new { reason = "La persona ya no firmará." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("cancelled", (await Body(cancelled)).Status);

        var history = await admin.GetFromJsonAsync<List<AppointmentBody>>(
            $"/api/v1/applications/{applicationId}/signing-appointments", CancellationToken.None);
        Assert.Contains(history!, row => row.Id == first.Id && row.Status == "superseded");
        Assert.Contains(history!, row => row.Id == second.Id && row.Status == "cancelled");

        var noPlace = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{applicationId}/signing-appointments",
            new { scheduledAt = scheduledAt.AddDays(3), durationMin = 30, mode = "in_person" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noPlace.StatusCode);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var notices = await db.NotificationLog.AsNoTracking()
            .Where(row => row.SubjectRef == first.Id || row.SubjectRef == second.Id)
            .Select(row => row.TemplateKey)
            .ToListAsync();
        Assert.Contains("signing.scheduled", notices);
        Assert.Contains("signing.rescheduled", notices);
        Assert.Contains("signing.cancelled", notices);
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_requester_cannot_schedule_the_signing()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var applicationId = await SeedAsync();
        var email = $"signing-requester-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Requester);
        using var requester = await SignedInAsync(factory, email);

        var denied = await requester.PostAsJsonAsync(
            $"/api/v1/applications/{applicationId}/signing-appointments",
            new { scheduledAt = DateTimeOffset.UtcNow.AddDays(5), durationMin = 30, mode = "phone" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private async Task<Guid> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"SA-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"SA-{suffix}-P",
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

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register($"Firma {suffix}", $"signing-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return application.Id;
    }

    private static async Task<AppointmentBody> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<AppointmentBody>(CancellationToken.None))!;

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

    private sealed record AppointmentBody(Guid Id, string Status);

    private sealed record TokenBody(string AccessToken);
}
