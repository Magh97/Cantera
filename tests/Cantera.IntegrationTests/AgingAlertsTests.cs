using Cantera.Domain.Candidates;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Org;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-099. An application past its stage target alerts the assigned recruiter once per stay; the
/// next pass sees the event and stays silent.
/// </summary>
public sealed class AgingAlertsTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public AgingAlertsTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_overdue_application_alerts_once_while_it_stays()
    {
        var (applicationId, recruiterId) = await SeedAsync();

        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);

        var job = new EfAgingAlertsJob(
            db, tenant, _fixture.Clock, new EfWorkingDays(db, tenant), new EfNotifier(db, tenant));

        Assert.Equal(1, await job.RunAsync(CancellationToken.None));
        Assert.Equal(0, await job.RunAsync(CancellationToken.None));

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);

        Assert.True(await read.InAppNotifications.AsNoTracking()
            .AnyAsync(row => row.UserId == recruiterId && row.TemplateKey == "aging.overdue"));
        Assert.True(await read.ProcessEvents.AsNoTracking()
            .AnyAsync(row => row.EntityId == applicationId && row.Action == "aging.alerted"));

        await transaction.CommitAsync();
    }

    private async Task<(Guid ApplicationId, Guid RecruiterId)> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = _fixture.Clock.UtcNow;

        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"AG-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"AG-{suffix}-P",
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new Domain.Catalogs.JobTemplate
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

        db.RequestAssignments.Add(new RequestAssignment
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            RecruiterUserId = admin.Id,
            AssignedBy = admin.Id,
            AssignedAt = now.AddDays(-40),
            Active = true,
        });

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

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = now };
        candidate.Register($"Aging {suffix}", $"aging-{suffix}@example.test", phone: null);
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

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"update application set current_since = {now.AddDays(-30)} where id = {application.Id}");

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (application.Id, admin.Id);
    }
}
