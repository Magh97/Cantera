using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Offers;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-087 and OFF-01. An offer without a salary starts at the exact midpoint of the band the vacancy
/// froze; a provided salary is kept; a second offer for the same application is refused.
/// </summary>
public sealed class OfferCreationTests : IClassFixture<PostgresFixture>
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

    public OfferCreationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Without_a_salary_the_offer_starts_at_the_midpoint()
    {
        var seed = await SeedAsync("midpoint");

        await using var db = _fixture.CreateContext();
        var offer = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new CreateOfferCommand(null, new DateOnly(2027, 2, 1), null, "Seguro de gastos médicos"),
            CancellationToken.None);

        Assert.Equal(37_500m, offer.SalaryMonthly);
        Assert.Equal(30_000m, offer.BandMin);
        Assert.Equal(45_000m, offer.BandMax);
        Assert.Equal("draft", offer.Status);
        Assert.Equal("permanent", offer.ContractType);
        Assert.Equal("Seguro de gastos médicos", offer.Benefits);
    }

    [Fact]
    public async Task A_second_offer_for_the_same_application_is_refused()
    {
        var seed = await SeedAsync("duplicate");
        await using var db = _fixture.CreateContext();

        await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new CreateOfferCommand(40_000m, new DateOnly(2027, 3, 1), "temporary", null),
            CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                new CreateOfferCommand(null, new DateOnly(2027, 3, 1), null, null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.Conflict, refusal.Code);
    }

    [Fact]
    public async Task An_unknown_contract_type_is_refused_before_the_write()
    {
        var seed = await SeedAsync("type");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                new CreateOfferCommand(null, new DateOnly(2027, 4, 1), "freelance", null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("contractType", refusal.Field);
    }

    [Fact]
    public async Task A_salary_outside_the_band_is_refused_without_an_approver()
    {
        var seed = await SeedAsync("band");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                new CreateOfferCommand(52_000m, new DateOnly(2027, 5, 1), null, null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.OfferOutOfBand, refusal.Code);
        Assert.Equal("salaryMonthly", refusal.Field);
    }

    [Fact]
    public async Task An_approver_overrides_the_band_with_a_reason_and_the_audit_names_it()
    {
        var seed = await SeedAsync("override");
        await using var db = _fixture.CreateContext();

        var offer = await Handler(db, seed.ActorId, "recruiter,approver").HandleAsync(
            seed.ApplicationId,
            new CreateOfferCommand(
                52_000m,
                new DateOnly(2027, 6, 1),
                "permanent",
                null,
                "La banda no alcanza para el perfil; dirección lo autorizó."),
            CancellationToken.None);

        Assert.Equal(52_000m, offer.SalaryMonthly);
        Assert.Equal("La banda no alcanza para el perfil; dirección lo autorizó.", offer.BandOverrideReason);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var audit = await read.AuditLog.AsNoTracking()
            .SingleAsync(row => row.Entity == "offer" && row.Action == "band_override");

        Assert.Equal(offer.Id, audit.EntityId);
        Assert.Equal("La banda no alcanza para el perfil; dirección lo autorizó.", audit.Reason);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task An_approver_without_a_reason_cannot_override()
    {
        var seed = await SeedAsync("noreason");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId, "approver").HandleAsync(
                seed.ApplicationId,
                new CreateOfferCommand(52_000m, new DateOnly(2027, 7, 1), null, null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.OfferOutOfBand, refusal.Code);
        Assert.Equal("overrideReason", refusal.Field);
    }

    [Fact]
    public async Task Extending_uses_the_business_days_of_the_tenant()
    {
        var seed = await SeedAsync("extend");
        await using var db = _fixture.CreateContext();

        var created = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new CreateOfferCommand(null, new DateOnly(2027, 8, 1), null, null),
            CancellationToken.None);

        var extended = await ExtendHandler(db, seed.ActorId).HandleAsync(created.Id, null, CancellationToken.None);

        Assert.Equal("extended", extended.Status);

        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);
        Assert.Equal(BusinessDays.Add(today, 5), extended.ExpiresOn);
        Assert.True(extended.ExpiresOn!.Value.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
    }

    [Fact]
    public async Task An_expiry_in_the_past_is_refused()
    {
        var seed = await SeedAsync("pastextend");
        await using var db = _fixture.CreateContext();

        var created = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new CreateOfferCommand(null, new DateOnly(2027, 9, 1), null, null),
            CancellationToken.None);

        var yesterday = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime).AddDays(-1);

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            ExtendHandler(db, seed.ActorId).HandleAsync(created.Id, yesterday, CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("expiresOn", refusal.Field);
    }

    private CreateOfferHandler Handler(CanteraDbContext db, Guid actorId, string role = "recruiter")
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        var actor = new Actor(actorId, role);
        return new CreateOfferHandler(
            new EfOfferDirectory(db, tenant, new EfAuditWriter(db, actor, tenant), _fixture.Clock),
            actor);
    }

    private ExtendOfferHandler ExtendHandler(CanteraDbContext db, Guid actorId, string role = "recruiter")
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        var actor = new Actor(actorId, role);
        return new ExtendOfferHandler(
            new EfOfferDirectory(db, tenant, new EfAuditWriter(db, actor, tenant), _fixture.Clock));
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"OF-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"OF-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
            RequesterId = actor.Id,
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

        var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona Ofertada", $"offer-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);

        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(application.Id, actor.Id);
    }

    private sealed record Seed(Guid ApplicationId, Guid ActorId);

    private sealed class Actor(Guid actorId, string role) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => role;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
