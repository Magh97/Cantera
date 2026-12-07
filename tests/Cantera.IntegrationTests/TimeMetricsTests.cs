using System.Net.Http.Json;
using Cantera.Application.Offers;
using Cantera.Application.Reports;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Contracts;
using Cantera.Domain.Offers;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Org;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-093. The time metrics read the application, its first move and the contract: response, aging,
/// stage duration and time to fill are the working days between the same events the screen names.
/// </summary>
public sealed class TimeMetricsTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public TimeMetricsTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_report_counts_response_aging_stage_and_fill_from_the_events()
    {
        var (requestId, applicationId, organizationId, recruiterId) = await SeedAsync();
        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);

        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var directory = new EfTimeMetricsDirectory(
            db, tenant, _fixture.Clock, new EfWorkingDays(db, tenant));

        var report = await directory.ReadAsync(
            new ReportRange(today.AddDays(-30), today), null, null, CancellationToken.None);

        Assert.Equal(1, report.Response.Count);
        Assert.True(report.Response.AverageDays >= 0);
        Assert.NotEmpty(report.Stages);
        Assert.Contains(report.Stages, row => row.Count == 1);
        Assert.Contains(report.Recruiters, row => row.Exits == 1);
        Assert.Equal(today, DateOnly.FromDateTime(report.To.UtcDateTime));

        var byRecruiter = await directory.ReadAsync(
            new ReportRange(today.AddDays(-30), today), organizationId, recruiterId, CancellationToken.None);
        Assert.Equal(1, byRecruiter.Response.Count);
        Assert.Contains(byRecruiter.Recruiters, row => row.RecruiterId == recruiterId);

        var otherRecruiter = await directory.ReadAsync(
            new ReportRange(today.AddDays(-30), today), organizationId, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(0, otherRecruiter.Response.Count);

        var otherOrganization = await directory.ReadAsync(
            new ReportRange(today.AddDays(-30), today), Guid.NewGuid(), null, CancellationToken.None);
        Assert.Equal(0, otherOrganization.Response.Count);
        Assert.All(otherOrganization.Aging, row => Assert.Equal(0, row.Count));
    }

    [Fact]
    public async Task The_dashboard_exports_a_workbook()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = "Cantera.2026!" },
            CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/reports/time-metrics/export", CancellationToken.None);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
        Assert.True((await response.Content.ReadAsByteArrayAsync(CancellationToken.None)).Length > 0);
    }

    [Fact]
    public async Task A_recruiter_reads_only_their_own_time_metrics()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"time-recruiter-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, "Cantera.2026!", Cantera.Domain.Iam.RoleKeys.Recruiter);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = "Cantera.2026!" }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var other = await client.GetAsync(
            $"/api/v1/reports/time-metrics?recruiterId={Guid.NewGuid()}", CancellationToken.None);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, other.StatusCode);

        var own = await client.GetAsync("/api/v1/reports/time-metrics", CancellationToken.None);
        Assert.Equal(System.Net.HttpStatusCode.OK, own.StatusCode);
    }

    private sealed record TokenBody(string AccessToken);

    private async Task<(Guid RequestId, Guid ApplicationId, Guid OrganizationId, Guid RecruiterId)> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stages = await db.PipelineStages.OrderBy(row => row.Position).ToListAsync();
        var received = stages.Single(row => row.Key == "received");
        var screening = stages.Single(row => row.Key == "screening");
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = _fixture.Clock.UtcNow;

        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = $"TM-ORG-{suffix}"[..14],
            Name = $"Organización {suffix}",
            LegalName = $"Organización {suffix}, S.A. de C.V.",
            Kind = OrganizationKinds.Internal,
        };
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            OrganizationId = organization.Id,
            Code = $"TM-{suffix}",
            Name = $"Unidad {suffix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"TM-{suffix}-P",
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

        var sentAt = now.AddDays(-4);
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
            SentAt = sentAt,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        db.RequestAssignments.Add(new RequestAssignment
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            RecruiterUserId = admin.Id,
            AssignedBy = admin.Id,
            AssignedAt = now.AddDays(-5),
            Active = true,
        });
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

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = now };
        candidate.Register($"Tiempos {suffix}", $"time-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = screening.Id,
            PreviousStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"update candidate set created_at = {now.AddDays(-10)} where id = {candidate.Id}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"update application set current_since = {now.AddDays(-2)} where id = {application.Id}");

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = application.Id,
            FromStageId = received.Id,
            ToStageId = screening.Id,
            ActorId = admin.Id,
            OccurredAt = now.AddDays(-3),
        });

        var file = new StoredFile
        {
            TenantId = _fixture.Login.Id,
            StorageKey = $"tests/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 64,
            Mime = "application/pdf",
            OriginalName = "contrato.pdf",
            UploadedBy = admin.Id,
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        db.Contracts.Add(new Contract
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = application.Id,
            FileId = file.Id,
            ContentHash = file.Sha256,
            SignatureDate = DateOnly.FromDateTime(now.UtcDateTime),
            SignerName = "Ana Firmante",
            ContractType = ContractType.Permanent,
            StartDate = DateOnly.FromDateTime(now.UtcDateTime),
            RegisteredBy = admin.Id,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (request.Id, application.Id, organization.Id, admin.Id);
    }
}
