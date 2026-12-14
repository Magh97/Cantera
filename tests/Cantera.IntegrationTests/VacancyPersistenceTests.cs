using Cantera.Application.Abstractions;
using Cantera.Application.Vacancies;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-037 and JOB-02. The criterion is the snapshot: a vacancy keeps the version of the template it
/// was born from and the whole text, and revising the template afterwards changes nothing inside it.
/// The rest proves the three tables refuse what they promise — one vacancy per request, one channel
/// per vacancy, and a publication that claims to be published without a URL.
/// </summary>
public sealed class VacancyPersistenceTests : IClassFixture<PostgresFixture>
{
    private static readonly VacancySnapshot Snapshot = new(
        "Gerencia de cuentas clave",
        "Sostener y crecer las cuentas estratégicas del corredor norte",
        "Responsable de la relación con las diez cuentas de mayor facturación.",
        42000m,
        58000m,
        1,
        ["Plan anual de cuenta por cliente", "Negociación de renovaciones"],
        [new VacancySkill("CRM", true), new VacancySkill("Inglés", false)],
        ["Carta de antecedentes", "Identificación oficial"],
        "Gerencia de cuentas clave",
        "Operaciones comerciales");

    private readonly PostgresFixture _fixture;

    public VacancyPersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_vacancy_keeps_its_snapshot_when_the_template_is_revised()
    {
        var seed = await SeedAsync("snap");

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.Vacancies.Add(VacancyFor(seed));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        // The template is versioned, not edited: a revision is a new row and the old one is retired.
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            var original = await db.JobTemplates.SingleAsync(template => template.Id == seed.Template.Id);
            original.Active = false;

            db.JobTemplates.Add(new JobTemplate
            {
                TenantId = _fixture.Acme.Id,
                UnitId = seed.UnitId,
                PositionId = seed.PositionId,
                Name = "Gerencia de cuentas clave (revisada)",
                Purpose = "Otro propósito",
                Description = "Otra descripción",
                SalaryMin = 50000m,
                SalaryMax = 70000m,
                Version = seed.Template.Version + 1,
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stored = await read.Vacancies
            .AsNoTracking()
            .SingleAsync(vacancy => vacancy.RequestId == seed.RequestId);

        Assert.Equal(1, stored.TemplateVersion);
        Assert.Equal(Snapshot.Name, stored.TemplateSnapshot.Name);
        Assert.Equal(Snapshot.Description, stored.TemplateSnapshot.Description);
        Assert.Equal(Snapshot.SalaryMin, stored.TemplateSnapshot.SalaryMin);
        Assert.Equal(Snapshot.SalaryMax, stored.TemplateSnapshot.SalaryMax);
        Assert.Equal(Snapshot.Responsibilities, stored.TemplateSnapshot.Responsibilities);
        Assert.Equal(Snapshot.Skills, stored.TemplateSnapshot.Skills);
        Assert.Equal(Snapshot.Documents, stored.TemplateSnapshot.Documents);
        Assert.Equal(2, stored.Openings);
        Assert.Equal(VacancyStatus.Open, stored.Status);
        Assert.Equal(VacancyVisibility.External, stored.Visibility);

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task A_request_becomes_one_vacancy()
    {
        var seed = await SeedAsync("once");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Vacancies.Add(VacancyFor(seed));
        await db.SaveChangesAsync();

        db.Vacancies.Add(VacancyFor(seed));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task A_channel_is_selected_once_per_vacancy_with_its_template()
    {
        var seed = await SeedAsync("chan");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var vacancy = VacancyFor(seed);
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var (channelId, templateId) = await PublicationTemplateAsync(db, seed.Suffix);

        db.VacancyChannels.Add(new VacancyChannel
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            ChannelId = channelId,
            PublicationTemplateId = templateId,
        });
        await db.SaveChangesAsync();

        db.VacancyChannels.Add(new VacancyChannel
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            ChannelId = channelId,
            PublicationTemplateId = templateId,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task A_publication_that_claims_to_be_published_needs_a_url()
    {
        var seed = await SeedAsync("pub");
        var linkId = await LinkAsync(seed);

        Guid requesterId;
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
            requesterId = (await db.UserAccounts.FirstAsync()).Id;
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.PublicationRecords.Add(new PublicationRecord
            {
                TenantId = _fixture.Acme.Id,
                VacancyChannelId = linkId,
                PublishedAt = DateTimeOffset.UtcNow,
                Status = PublicationStatus.Published,
                RecordedBy = requesterId,
            });

            var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("publication_record_url_check", ((PostgresException)failure.InnerException!).ConstraintName);
        }

        // A paused publication has nothing to open, so it needs no address.
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.PublicationRecords.Add(new PublicationRecord
            {
                TenantId = _fixture.Acme.Id,
                VacancyChannelId = linkId,
                PublishedAt = DateTimeOffset.UtcNow,
                Status = PublicationStatus.Paused,
                RecordedBy = requesterId,
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task The_list_page_after_a_cursor_continues_after_the_last_vacancy()
    {
        var seeds = new[]
        {
            await SeedAsync("vcur-a"),
            await SeedAsync("vcur-b"),
            await SeedAsync("vcur-c"),
        };

        var created = new List<Guid>();

        foreach (var (seed, index) in seeds.Select((seed, index) => (seed, index)))
        {
            await using var db = _fixture.CreateContext();
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            var vacancy = VacancyFor(seed);
            vacancy.Folio = $"VAC-CUR-{index}";
            db.Vacancies.Add(vacancy);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            created.Add(vacancy.Id);
        }

        await using var provider = _fixture.BuildServices();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(_fixture.Acme.Id);
        var directory = scope.ServiceProvider.GetRequiredService<IVacancyDirectory>();

        var first = await directory.ListVisibleAsync(
            VacancyStatus.Open, null, null, _fixture.Clock.UtcNow, CancellationToken.None, take: 2);

        Assert.Equal(2, first.Count);

        var second = await directory.ListVisibleAsync(
            VacancyStatus.Open, null, null, _fixture.Clock.UtcNow, CancellationToken.None,
            first[^1].Id, 1);

        var last = Assert.Single(second);
        Assert.Equal(created.Except(first.Select(row => row.Id)).Single(), last.Id);

        var refused = await Assert.ThrowsAsync<DomainException>(() => directory.ListVisibleAsync(
            VacancyStatus.Open, null, null, _fixture.Clock.UtcNow, CancellationToken.None, Guid.NewGuid(), 2));

        Assert.Equal(ErrorCodes.ValidationFailed, refused.Code);
        Assert.Equal("cursor", refused.Field);
    }

    private Vacancy VacancyFor(Seed seed) => new()
    {
        TenantId = _fixture.Acme.Id,
        RequestId = seed.RequestId,
        TemplateId = seed.Template.Id,
        TemplateVersion = seed.Template.Version,
        TemplateSnapshot = Snapshot,
        UnitId = seed.UnitId,
        PositionId = seed.PositionId,
        Openings = 2,
        TargetDate = new DateOnly(2026, 4, 1),
    };

    private async Task<(Guid ChannelId, Guid TemplateId)> PublicationTemplateAsync(CanteraDbContext db, string suffix)
    {
        var channel = await db.PublicationChannels.FirstAsync(candidate => candidate.Active);

        var template = new PublicationTemplate
        {
            TenantId = _fixture.Acme.Id,
            ChannelId = channel.Id,
            Name = $"Anuncio {suffix}",
            TitlePattern = "{puesto}",
            BodyTemplate = "{descripcion}",
            CharacterLimit = 1300,
        };

        db.PublicationTemplates.Add(template);
        await db.SaveChangesAsync();

        return (channel.Id, template.Id);
    }

    private async Task<Guid> LinkAsync(Seed seed)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var vacancy = VacancyFor(seed);
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var (channelId, templateId) = await PublicationTemplateAsync(db, seed.Suffix);

        var link = new VacancyChannel
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            ChannelId = channelId,
            PublicationTemplateId = templateId,
        };

        db.VacancyChannels.Add(link);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return link.Id;
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"VA-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"VA-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
            Name = $"Gerencia de cuentas clave {prefix}",
            Purpose = "Sostener y crecer las cuentas estratégicas del corredor norte",
            Description = "Responsable de la relación con las diez cuentas de mayor facturación.",
            SalaryMin = 42000m,
            SalaryMax = 58000m,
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
            Headcount = 2,
            Justification = "La gerencia quedó vacante y sostiene las cuentas del corredor norte del país.",
            BudgetMonthly = 52000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = requester.Id,
        };

        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(unit.Id, position.Id, template, request.Id, prefix);
    }

    private sealed record Seed(
        Guid UnitId, Guid PositionId, JobTemplate Template, Guid RequestId, string Suffix);
}
