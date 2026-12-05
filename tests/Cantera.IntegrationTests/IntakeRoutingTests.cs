using Cantera.Application.Intakes;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Intakes;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-055, CVS-04 and JOB-07. Routing fixes the vacancy and the channel the application will inherit,
/// and refuses a vacancy that is no longer open without changing the receipt. Rejecting needs a
/// reason, and a receipt nobody routed stays unrouted.
/// </summary>
public sealed class IntakeRoutingTests : IClassFixture<PostgresFixture>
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

    public IntakeRoutingTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Routing_fixes_the_vacancy_and_the_channel_the_application_will_inherit()
    {
        var seed = await SeedAsync("route");
        var intakeId = await IntakeAsync();

        await using var db = _fixture.CreateContext();
        var view = await Handler(db).RouteAsync(intakeId, seed.VacancyId, seed.ChannelId, CancellationToken.None);

        Assert.Equal("routed", view.Status);
        Assert.Equal(seed.VacancyId, view.VacancyId);
        Assert.Equal(seed.ChannelId, view.SourceChannelId);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var stored = await read.Intakes.AsNoTracking().SingleAsync(intake => intake.Id == intakeId);
        Assert.Equal(IntakeStatus.Routed, stored.Status);
        Assert.Equal(seed.ChannelId, stored.SourceChannelId);
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_vacancy_that_is_not_open_refuses_the_route_and_the_intake_stays_unrouted()
    {
        var seed = await SeedAsync("paused");
        var intakeId = await IntakeAsync();

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
            var vacancy = await db.Vacancies.SingleAsync(candidate => candidate.Id == seed.VacancyId);
            vacancy.Status = VacancyStatus.Paused;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var refusal = await Assert.ThrowsAsync<DomainException>(() =>
                Handler(db).RouteAsync(intakeId, seed.VacancyId, seed.ChannelId, CancellationToken.None));

            Assert.Equal(ErrorCodes.VacancyStateInvalid, refusal.Code);
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var stored = await read.Intakes.AsNoTracking().SingleAsync(intake => intake.Id == intakeId);
        Assert.Equal(IntakeStatus.Unrouted, stored.Status);
        Assert.Null(stored.VacancyId);
        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task A_channel_the_vacancy_does_not_publish_on_is_refused()
    {
        var seed = await SeedAsync("channel");
        var intakeId = await IntakeAsync();

        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db).RouteAsync(intakeId, seed.VacancyId, seed.OtherChannelId, CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("channelId", refusal.Field);
    }

    [Fact]
    public async Task Rejecting_needs_a_reason_and_leaves_the_receipt_rejected()
    {
        var intakeId = await IntakeAsync();

        await using (var db = _fixture.CreateContext())
        {
            var refusal = await Assert.ThrowsAsync<DomainException>(() =>
                Handler(db).RejectAsync(intakeId, "   ", CancellationToken.None));

            Assert.Equal(ErrorCodes.RejectionReasonRequired, refusal.Code);
        }

        await using (var db = _fixture.CreateContext())
        {
            var view = await Handler(db).RejectAsync(intakeId, "No trae CV.", CancellationToken.None);
            Assert.Equal("rejected", view.Status);
        }

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var stored = await read.Intakes.AsNoTracking().SingleAsync(intake => intake.Id == intakeId);
        Assert.Equal(IntakeStatus.Rejected, stored.Status);
        Assert.Equal("No trae CV.", stored.RejectionReason);
        await transaction.CommitAsync();
    }

    private IntakeRoutingHandlers Handler(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new IntakeRoutingHandlers(new EfIntakeDirectory(db, tenant, new EfNotifier(db, tenant)));
    }

    private async Task<Guid> IntakeAsync()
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
            "postulante@example.test",
            "Mi CV",
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero),
            uploadedBy: null,
            messageId: $"m-{Guid.NewGuid():N}",
            CancellationToken.None);

        return view.Id;
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"IR-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"IR-{prefix}-P-{Guid.NewGuid():N}"[..20],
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

        var channels = await db.PublicationChannels.OrderBy(channel => channel.Key).Take(2).ToListAsync();

        var publicationTemplate = new PublicationTemplate
        {
            TenantId = _fixture.Acme.Id,
            ChannelId = channels[0].Id,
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
            ChannelId = channels[0].Id,
            PublicationTemplateId = publicationTemplate.Id,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(vacancy.Id, channels[0].Id, channels[1].Id);
    }

    private sealed record Seed(Guid VacancyId, Guid ChannelId, Guid OtherChannelId);
}
