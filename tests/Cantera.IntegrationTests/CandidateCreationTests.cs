using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Pipeline;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Intakes;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-056, CAN-01 and CAN-04. Without consent there is no candidate; with it, the receipt is linked,
/// the application opens in Recepción and carries the channel the receipt was routed through, the
/// consent records its version and instant, and the timeline says who did it.
/// </summary>
public sealed class CandidateCreationTests : IClassFixture<PostgresFixture>
{
    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de prueba",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de prueba",
        "Unidad de prueba");

    private readonly PostgresFixture _fixture;

    public CandidateCreationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Without_consent_there_is_no_candidate()
    {
        var seed = await SeedAsync("noconsent");
        var sender = $"sin-consentimiento-{Guid.NewGuid():N}"[..40] + "@example.test";
        var intakeId = await IntakeAsync(sender);
        await RouteAsync(intakeId, seed.VacancyId, seed.ChannelId);

        await using var db = _fixture.CreateContext();
        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(
                intakeId, "Ana Prueba", null, null, "2026-01", consentAccepted: false, CancellationToken.None));

        Assert.Equal(ErrorCodes.ConsentRequired, refusal.Code);
        Assert.Equal("noticeVersion", refusal.Field);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        Assert.Equal(0, await read.Candidates.CountAsync(candidate => candidate.Email == sender));
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task With_consent_the_receipt_is_linked_and_the_application_opens_in_recepcion()
    {
        var seed = await SeedAsync("consent");
        var sender = $"con-consentimiento-{Guid.NewGuid():N}"[..40] + "@example.test";
        var intakeId = await IntakeAsync(sender);
        await RouteAsync(intakeId, seed.VacancyId, seed.ChannelId);

        await using var db = _fixture.CreateContext();
        var view = await Handler(db, seed.ActorId).HandleAsync(
            intakeId, "Ana Prueba", email: null, phone: null, "2026-01", consentAccepted: true, CancellationToken.None);

        Assert.Equal("Ana Prueba", view.FullName);
        Assert.Equal(sender, view.Email);
        Assert.Equal(seed.ChannelId, view.SourceChannelId);
        Assert.Equal(seed.VacancyId, view.VacancyId);
        Assert.Equal(seed.ReceivedStageId, view.StageId);
        Assert.Equal("Recepción", view.StageName);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var intake = await read.Intakes.AsNoTracking().SingleAsync(candidate => candidate.Id == intakeId);
        Assert.Equal(view.Id, intake.CandidateId);

        var application = await read.Applications.AsNoTracking().SingleAsync(candidate => candidate.Id == view.ApplicationId);
        Assert.Equal(seed.ChannelId, application.SourceChannelId);
        Assert.Equal(seed.ReceivedStageId, application.CurrentStageId);
        Assert.Null(application.PreviousStageId);
        Assert.Equal(ApplicationStatus.Active, application.Status);

        var consent = await read.CandidateConsents.AsNoTracking().SingleAsync(candidate => candidate.CandidateId == view.Id);
        Assert.Equal("2026-01", consent.NoticeVersion);
        Assert.Equal(_fixture.Clock.UtcNow, consent.AcceptedAt, TimeSpan.FromMicroseconds(1));
        Assert.Contains("recepción", consent.Evidence, StringComparison.OrdinalIgnoreCase);

        var timeline = await read.CandidateEvents.AsNoTracking().SingleAsync(candidate => candidate.CandidateId == view.Id);
        Assert.Equal("created", timeline.Kind);
        Assert.Equal(seed.ActorId, timeline.ActorId);
        Assert.Equal(intakeId.ToString("D"), timeline.Payload["intakeId"]!.GetValue<string>());

        // V2-012. The portal access is born with the candidate; the CURP hash arrives with the profile.
        var identity = await read.CandidatePortalIdentities.AsNoTracking()
            .SingleAsync(candidate => candidate.CandidateId == view.Id);
        Assert.Null(identity.CurpHash);
        Assert.True(identity.ExpiresAt > _fixture.Clock.UtcNow);
        Assert.NotEqual(Guid.Empty, identity.AccessId);

        await transaction.CommitAsync();
    }

    private CreateCandidateHandler Handler(CanteraDbContext db, Guid actorId)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        return new CreateCandidateHandler(
            new EfCandidateDirectory(db, tenant, _fixture.Clock, new AesSecretProtector(PostgresFixture.SigningKey)),
            new Actor(actorId));
    }

    private async Task<Guid> IntakeAsync(string sender)
    {
        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        var view = await new EfIntakeDirectory(db, tenant, new EfNotifier(db, tenant)).RecordAsync(
            new StoredBlob(
                $"acme/intake/{Guid.NewGuid():N}",
                Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
                1024,
                "application/pdf",
                "cv.pdf"),
            sender,
            "Mi CV",
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero),
            uploadedBy: null,
            messageId: $"m-{Guid.NewGuid():N}",
            CancellationToken.None);

        return view.Id;
    }

    private async Task RouteAsync(Guid intakeId, Guid vacancyId, Guid channelId)
    {
        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await new EfIntakeDirectory(db, tenant, new EfNotifier(db, tenant)).RouteAsync(intakeId, vacancyId, channelId, CancellationToken.None);
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stages = await db.PipelineStages.OrderBy(stage => stage.Position).ToListAsync();
        if (stages.Count == 0)
        {
            stages = PipelineCatalog.StagesFor(_fixture.Acme.Id).ToList();
            db.PipelineStages.AddRange(stages);
            await db.SaveChangesAsync();
        }

        var received = stages.OrderBy(stage => stage.Position).First();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"CC-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"CC-{prefix}-P-{Guid.NewGuid():N}"[..20],
            Title = $"Puesto {prefix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {prefix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);

        var requester = await db.UserAccounts.FirstAsync();

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Acme.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = requester.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Acme.Id,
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

        var channel = await db.PublicationChannels.OrderBy(candidate => candidate.Key).FirstAsync();

        var publicationTemplate = new PublicationTemplate
        {
            TenantId = _fixture.Acme.Id,
            ChannelId = channel.Id,
            Name = $"Anuncio {prefix}",
            TitlePattern = "{puesto}",
            BodyTemplate = "{descripcion}",
            CharacterLimit = 1300,
        };
        db.PublicationTemplates.Add(publicationTemplate);
        await db.SaveChangesAsync();

        db.VacancyChannels.Add(new VacancyChannel
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            ChannelId = channel.Id,
            PublicationTemplateId = publicationTemplate.Id,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(vacancy.Id, channel.Id, received.Id, requester.Id);
    }

    private sealed record Seed(Guid VacancyId, Guid ChannelId, Guid ReceivedStageId, Guid ActorId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
