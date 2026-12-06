using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-041. The three new request kinds keep their own fields, the schedule keeps its instant, and a
/// fixed approver belongs to exactly one unit or one organization, with one level per scope.
/// </summary>
public sealed class RequestModelTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public RequestModelTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_new_kinds_keep_their_fields_and_the_schedule_its_instant()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var seed = await SeedAsync(db);
        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);
        var raw = _fixture.Clock.UtcNow.AddDays(2);
        // PostgreSQL keeps microseconds; comparing the untruncated instant would fail by 100ns.
        var scheduled = new DateTimeOffset(
            raw.UtcTicks - (raw.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);

        var temporary = Request(seed, RequestKind.Temporary);
        temporary.TargetStartDate = today;
        temporary.TemporaryEndDate = today.AddMonths(3);
        temporary.ScheduledAt = scheduled;

        var extension = Request(seed, RequestKind.Extension);
        extension.TargetStartDate = today.AddMonths(3);
        extension.TemporaryEndDate = today.AddMonths(6);
        extension.ExtendsRequestId = temporary.Id;

        var termination = Request(seed, RequestKind.Termination);
        termination.TerminatesEmployeeId = seed.EmployeeId;
        termination.TerminationDate = today.AddDays(15);
        termination.TerminationKind = TerminationKind.Involuntary;

        db.HeadcountRequests.AddRange(temporary, extension, termination);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);

        var savedTemporary = await read.HeadcountRequests.AsNoTracking()
            .SingleAsync(row => row.Id == temporary.Id);
        Assert.Equal(RequestKind.Temporary, savedTemporary.Kind);
        Assert.Equal(today.AddMonths(3), savedTemporary.TemporaryEndDate);
        Assert.Equal(scheduled, savedTemporary.ScheduledAt);
        Assert.Null(savedTemporary.SentAt);

        var savedExtension = await read.HeadcountRequests.AsNoTracking()
            .SingleAsync(row => row.Id == extension.Id);
        Assert.Equal(RequestKind.Extension, savedExtension.Kind);
        Assert.Equal(temporary.Id, savedExtension.ExtendsRequestId);
        Assert.Equal(today.AddMonths(6), savedExtension.TemporaryEndDate);

        var savedTermination = await read.HeadcountRequests.AsNoTracking()
            .SingleAsync(row => row.Id == termination.Id);
        Assert.Equal(RequestKind.Termination, savedTermination.Kind);
        Assert.Equal(seed.EmployeeId, savedTermination.TerminatesEmployeeId);
        Assert.Equal(today.AddDays(15), savedTermination.TerminationDate);
        Assert.Equal(TerminationKind.Involuntary, savedTermination.TerminationKind);

        await readTransaction.CommitAsync();
    }

    /// <summary>
    /// V2-041 with the V2-043 tenant default: an approver belongs to a unit, an organization or the
    /// tenant, never to a unit and an organization at once, with one level per scope.
    /// </summary>
    [Fact]
    public async Task An_approver_belongs_to_at_most_one_scope()
    {
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var seed = await SeedAsync(db);

            db.RequestApprovers.Add(new RequestApprover
            {
                TenantId = _fixture.Login.Id,
                UnitId = seed.UnitId,
                Level = 1,
                UserId = seed.RequesterId,
                CreatedAt = _fixture.Clock.UtcNow,
            });
            db.RequestApprovers.Add(new RequestApprover
            {
                TenantId = _fixture.Login.Id,
                OrganizationId = seed.OrganizationId,
                Level = 2,
                UserId = seed.RequesterId,
                CreatedAt = _fixture.Clock.UtcNow,
            });
            db.RequestApprovers.Add(new RequestApprover
            {
                TenantId = _fixture.Login.Id,
                Level = 1,
                UserId = seed.RequesterId,
                CreatedAt = _fixture.Clock.UtcNow,
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var duplicate = _fixture.CreateContext();
        await using var duplicateTransaction = await duplicate.BeginTenantTransactionAsync(_fixture.Login.Id);
        var unitId = await duplicate.RequestApprovers.AsNoTracking()
            .Where(row => row.UnitId != null)
            .Select(row => row.UnitId!.Value)
            .SingleAsync();
        var userId = await duplicate.RequestApprovers.AsNoTracking()
            .Select(row => row.UserId)
            .FirstAsync();

        duplicate.RequestApprovers.Add(new RequestApprover
        {
            TenantId = _fixture.Login.Id,
            UnitId = unitId,
            Level = 1,
            UserId = userId,
            CreatedAt = _fixture.Clock.UtcNow,
        });
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());

        await using var noScope = _fixture.CreateContext();
        await using var noScopeTransaction = await noScope.BeginTenantTransactionAsync(_fixture.Login.Id);
        noScope.RequestApprovers.Add(new RequestApprover
        {
            TenantId = _fixture.Login.Id,
            Level = 1,
            UserId = userId,
            CreatedAt = _fixture.Clock.UtcNow,
        });
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => noScope.SaveChangesAsync());

        await using var twoScopes = _fixture.CreateContext();
        await using var twoScopesTransaction = await twoScopes.BeginTenantTransactionAsync(_fixture.Login.Id);
        var organizationId = await twoScopes.RequestApprovers.AsNoTracking()
            .Where(row => row.OrganizationId != null)
            .Select(row => row.OrganizationId!.Value)
            .SingleAsync();
        twoScopes.RequestApprovers.Add(new RequestApprover
        {
            TenantId = _fixture.Login.Id,
            UnitId = unitId,
            OrganizationId = organizationId,
            Level = 4,
            UserId = userId,
            CreatedAt = _fixture.Clock.UtcNow,
        });
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => twoScopes.SaveChangesAsync());

        await using var otherTenant = _fixture.CreateContext();
        await using var otherTransaction = await otherTenant.BeginTenantTransactionAsync(_fixture.Acme.Id);
        Assert.Equal(0, await otherTenant.RequestApprovers.CountAsync());
        await otherTransaction.CommitAsync();
    }

    private async Task<Seed> SeedAsync(CanteraDbContext db)
    {
        var requester = await db.UserAccounts.AsNoTracking().FirstAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = $"ORG-{suffix}",
            Name = $"Organización {suffix}",
            LegalName = $"Organización {suffix}, S.A. de C.V.",
            CreatedAt = _fixture.Clock.UtcNow,
        };
        db.Organizations.Add(organization);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            Code = $"RM-{suffix}",
            Name = $"Unidad {suffix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"RM-{suffix}-P",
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

        var employee = new Employee
        {
            TenantId = _fixture.Login.Id,
            EmployeeNumber = $"RM-{suffix}",
            FullName = $"Empleado {suffix}",
            PositionId = position.Id,
            UnitId = unit.Id,
            HireDate = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime.AddYears(-2)),
        };
        db.Employees.Add(employee);
        await db.SaveChangesAsync();

        return new Seed(
            unit.Id,
            position.Id,
            template.Id,
            requester.Id,
            organization.Id,
            employee.Id);
    }

    private HeadcountRequest Request(Seed seed, RequestKind kind) => new()
    {
        TenantId = _fixture.Login.Id,
        Kind = kind,
        UnitId = seed.UnitId,
        TemplateId = seed.TemplateId,
        PositionId = seed.PositionId,
        Justification = "La plaza sostiene una parte concreta del servicio.",
        BudgetMonthly = 36000m,
        FundingSource = "Presupuesto de operación",
        RequesterId = seed.RequesterId,
    };

    private sealed record Seed(
        Guid UnitId,
        Guid PositionId,
        Guid TemplateId,
        Guid RequesterId,
        Guid OrganizationId,
        Guid EmployeeId);
}
