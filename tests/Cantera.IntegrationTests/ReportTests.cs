using Cantera.Application.Reports;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Contracts;
using Cantera.Domain.Interviews;
using Cantera.Domain.Offers;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-109, RPT-01 to RPT-04. One tenant of its own (Reports) so the cohort is exact: two applications
/// in the range, one reaches the interview and the contract, the publication costs 100 and the
/// approval and registration happen the same day.
/// </summary>
public sealed class ReportTests : IClassFixture<PostgresFixture>
{
    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de reporte",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de reporte",
        "Unidad de reporte");

    private readonly PostgresFixture _fixture;

    public ReportTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_four_reports_share_the_cohort_and_the_contracts()
    {
        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);
        var range = new ReportRange(today.AddDays(-1), today.AddDays(1));
        var (channelId, channelName) = await SeedAsync();

        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Reports.Id);
        var reports = new EfReportDirectory(db, tenant, _fixture.Clock);

        var funnel = await reports.FunnelAsync(range, organizations: null, CancellationToken.None);
        Assert.Equal(2, funnel.Total);
        Assert.Equal(2, funnel.Stages.Single(stage => stage.StageKey == "received").Count);
        Assert.Equal(1, funnel.Stages.Single(stage => stage.StageKey == "screening").Count);
        Assert.Equal(1, funnel.Stages.Single(stage => stage.StageKey == "interview").Count);
        Assert.Equal(1, funnel.Stages.Single(stage => stage.StageKey == "hired").Count);
        Assert.Equal(0.5, funnel.Stages.Single(stage => stage.StageKey == "screening").Conversion);

        var sources = await reports.SourcesAsync(range, organizations: null, CancellationToken.None);
        Assert.Equal(2, sources.Applications);
        var source = Assert.Single(sources.Sources);
        Assert.Equal(channelId, source.ChannelId);
        Assert.Equal(channelName, source.ChannelName);
        Assert.Equal(2, source.Applications);
        Assert.Equal(1, source.Interviews);
        Assert.Equal(1, source.Hires);
        Assert.Equal(0.5, source.HireRate);

        var time = await reports.TimeToFillAsync(range, organizations: null, CancellationToken.None);
        Assert.Equal(1, time.Hires);
        var timeRow = Assert.Single(time.Vacancies);
        Assert.Equal(1, timeRow.Hires);
        Assert.Equal(0, timeRow.AverageBusinessDays);

        var cost = await reports.CostPerHireAsync(range, organizations: null, CancellationToken.None);
        Assert.Equal(1, cost.Hires);
        Assert.Equal(100m, cost.TotalCost);
        Assert.Equal(100m, cost.CostPerHire);
        var costRow = Assert.Single(cost.Vacancies);
        Assert.Equal(100m, costRow.Cost);
        Assert.Equal(100m, costRow.CostPerHire);

        await AddDetailAsync();

        var sla = await reports.SlaAsync(range, organizations: null, CancellationToken.None);
        var screening = sla.Stages.Single(stage => stage.StageKey == "screening");
        Assert.Equal(1, screening.Applications);
        Assert.Equal(1, screening.WithinTarget);
        Assert.Equal(0, screening.MedianActualDays);

        var rejections = await reports.RejectionsAsync(range, organizations: null, CancellationToken.None);
        Assert.Equal(1, rejections.Total);
        var rejection = Assert.Single(rejections.Rejections);
        Assert.Equal("no_response", rejection.ReasonCode);
        Assert.Equal("received", rejection.StageKey);

        var terminations = await reports.TerminationsAsync(range, organizations: null, CancellationToken.None);
        Assert.Equal(1, terminations.Total);
        Assert.Equal(1, terminations.Voluntary);
        Assert.Equal(0, terminations.Involuntary);
        Assert.Single(terminations.Units);
        Assert.Single(terminations.Months);
    }

    private async Task AddDetailAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Reports.Id);

        var tenantId = _fixture.Reports.Id;
        var actor = await db.UserAccounts.FirstAsync(row => row.TenantId == tenantId);
        var received = await db.PipelineStages.SingleAsync(row => row.Key == "received");
        var rejected = await db.PipelineStages.SingleAsync(row => row.Kind == StageKind.Rejected);
        var channel = await db.PublicationChannels.FirstAsync(row => row.TenantId == tenantId);
        var vacancy = await db.Vacancies.FirstAsync(row => row.TenantId == tenantId);

        var candidate = new Candidate { TenantId = tenantId, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona Rechazada", $"rejected-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = tenantId,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = tenantId,
            ApplicationId = application.Id,
            FromStageId = received.Id,
            ToStageId = rejected.Id,
            ActorId = actor.Id,
            ReasonCode = "no_response",
            OccurredAt = _fixture.Clock.UtcNow,
        });

        application.MoveTo(rejected.Id, _fixture.Clock.UtcNow, close: true);

        var unit = new OrgUnit { TenantId = tenantId, Code = $"RT-{Guid.NewGuid():N}"[..12], Name = "Unidad de bajas" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            Code = $"RT-{Guid.NewGuid():N}"[..16],
            Title = "Puesto de bajas",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);

        db.Employees.Add(new Employee
        {
            TenantId = tenantId,
            EmployeeNumber = $"RT-{Guid.NewGuid():N}"[..12],
            FullName = "Persona que se fue",
            PositionId = position.Id,
            UnitId = unit.Id,
            HireDate = today.AddYears(-1),
            Status = EmployeeStatus.Terminated,
            TerminationKind = TerminationKind.Voluntary,
            TerminationDate = today,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<(Guid ChannelId, string ChannelName)> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Reports.Id);

        var tenantId = _fixture.Reports.Id;
        var actor = await db.UserAccounts.FirstAsync(row => row.TenantId == tenantId);
        var received = await db.PipelineStages.SingleAsync(row => row.Key == "received");
        var screening = await db.PipelineStages.SingleAsync(row => row.Key == "screening");
        var interview = await db.PipelineStages.SingleAsync(row => row.Key == "interview");
        var hired = await db.PipelineStages.SingleAsync(row => row.Key == "hired");
        var channel = await db.PublicationChannels.FirstAsync(row => row.TenantId == tenantId);

        var unit = new OrgUnit { TenantId = tenantId, Code = $"RP-{Guid.NewGuid():N}"[..12], Name = "Unidad de reporte" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            Code = $"RP-{Guid.NewGuid():N}"[..16],
            Title = "Puesto de reporte",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = "Plantilla de reporte",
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
            TenantId = tenantId,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = actor.Id,
            Status = RequestStatus.Approved,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        db.RequestApprovals.Add(new RequestApproval
        {
            TenantId = tenantId,
            RequestId = request.Id,
            Round = 1,
            Level = 2,
            Decision = ApprovalDecision.Approved,
            ActorId = actor.Id,
            RoleAtDecision = "direction",
        });

        var vacancy = new Vacancy
        {
            TenantId = tenantId,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = Snapshot,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var publicationTemplate = new PublicationTemplate
        {
            TenantId = tenantId,
            ChannelId = channel.Id,
            Name = "Anuncio de reporte",
            TitlePattern = "{puesto}",
            BodyTemplate = "Buscamos {puesto}.",
            CharacterLimit = 1300,
        };
        db.PublicationTemplates.Add(publicationTemplate);
        await db.SaveChangesAsync();

        var vacancyChannel = new VacancyChannel
        {
            TenantId = tenantId,
            VacancyId = vacancy.Id,
            ChannelId = channel.Id,
            PublicationTemplateId = publicationTemplate.Id,
        };
        db.VacancyChannels.Add(vacancyChannel);
        await db.SaveChangesAsync();

        db.PublicationRecords.Add(new PublicationRecord
        {
            TenantId = tenantId,
            VacancyChannelId = vacancyChannel.Id,
            PublishedAt = _fixture.Clock.UtcNow,
            Url = "https://example.test/reporte",
            Status = PublicationStatus.Published,
            Cost = 100m,
            RecordedBy = actor.Id,
        });

        var first = new Candidate { TenantId = tenantId, LastActivityAt = _fixture.Clock.UtcNow };
        first.Register("Primera Persona", $"first-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(first);

        var second = new Candidate { TenantId = tenantId, LastActivityAt = _fixture.Clock.UtcNow };
        second.Register("Segunda Persona", $"second-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(second);
        await db.SaveChangesAsync();

        var firstApplication = new CandidateApplication
        {
            TenantId = tenantId,
            VacancyId = vacancy.Id,
            CandidateId = first.Id,
            CurrentStageId = hired.Id,
            SourceChannelId = channel.Id,
            Status = ApplicationStatus.Closed,
        };
        var secondApplication = new CandidateApplication
        {
            TenantId = tenantId,
            VacancyId = vacancy.Id,
            CandidateId = second.Id,
            CurrentStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.AddRange(firstApplication, secondApplication);
        await db.SaveChangesAsync();

        foreach (var (from, to) in new[] { (received.Id, screening.Id), (screening.Id, interview.Id), (interview.Id, hired.Id) })
        {
            db.StageTransitions.Add(new StageTransition
            {
                TenantId = tenantId,
                ApplicationId = firstApplication.Id,
                FromStageId = from,
                ToStageId = to,
                ActorId = actor.Id,
                OccurredAt = _fixture.Clock.UtcNow,
            });
        }

        db.Interviews.Add(new Interview
        {
            TenantId = tenantId,
            ApplicationId = firstApplication.Id,
            ScheduledAt = _fixture.Clock.UtcNow,
            DurationMin = 45,
            Mode = InterviewMode.Video,
            Location = "https://meet.example.test/reporte",
            Status = InterviewStatus.Scheduled,
            CreatedBy = actor.Id,
        });

        var file = new StoredFile
        {
            TenantId = tenantId,
            StorageKey = $"test/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 128,
            Mime = "application/pdf",
            OriginalName = "contrato.pdf",
            UploadedBy = actor.Id,
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();

        db.Contracts.Add(new Contract
        {
            TenantId = tenantId,
            ApplicationId = firstApplication.Id,
            FileId = file.Id,
            ContentHash = file.Sha256,
            SignatureDate = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime),
            SignerName = "Ana Firmante",
            ContractType = ContractType.Permanent,
            StartDate = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime).AddDays(1),
            RegisteredBy = actor.Id,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (channel.Id, channel.Name);
    }
}
