using Cantera.Application.Abstractions;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-076 and V2-077. The worker honors the scheduled departures whose day has arrived and leaves
/// the future ones alone; the audit entry names the employee and the reason.
/// </summary>
public sealed class ScheduledDeparturesJobTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public ScheduledDeparturesJobTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_due_departure_closes_and_the_future_one_waits()
    {
        await using var db = _fixture.CreateContext();
        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);
        var (due, future) = await SeedAsync(db, today);

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var job = new EfCloseScheduledEmployeesJob(
            db,
            tenant,
            new EfAuditWriter(db, new Actor(Guid.NewGuid()), tenant),
            new EfNotifier(db, tenant),
            _fixture.Clock);

        var closed = await job.RunAsync(CancellationToken.None);
        Assert.Equal(1, closed);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);

        var finished = await read.Employees.AsNoTracking().SingleAsync(row => row.Id == due);
        Assert.Equal(EmployeeStatus.Terminated, finished.Status);
        Assert.Equal(today, finished.TerminationDate);
        Assert.Null(finished.ScheduledTerminationDate);

        var waiting = await read.Employees.AsNoTracking().SingleAsync(row => row.Id == future);
        Assert.Equal(EmployeeStatus.Active, waiting.Status);
        Assert.Equal(today.AddDays(5), waiting.ScheduledTerminationDate);

        Assert.True(await read.AuditLog.AsNoTracking()
            .AnyAsync(row => row.Entity == "employee" && row.EntityId == due && row.Action == "terminate"));

        await transaction.CommitAsync();
    }

    private async Task<(Guid Due, Guid Future)> SeedAsync(CanteraDbContext db, DateOnly today)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            Code = $"SD-{Guid.NewGuid():N}"[..12],
            Name = "Unidad de salida",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"SD-{Guid.NewGuid():N}"[..14],
            Title = "Puesto de salida",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];

        var due = new Employee
        {
            TenantId = _fixture.Login.Id,
            EmployeeNumber = $"DUE-{suffix}",
            FullName = "Temporal vencido",
            PositionId = position.Id,
            UnitId = unit.Id,
            HireDate = today.AddYears(-1),
            ScheduledTerminationDate = today,
            ScheduledTerminationKind = TerminationKind.Involuntary,
            ScheduledTerminationReason = "Fin del contrato temporal.",
        };

        var future = new Employee
        {
            TenantId = _fixture.Login.Id,
            EmployeeNumber = $"FUT-{suffix}",
            FullName = "Temporal vigente",
            PositionId = position.Id,
            UnitId = unit.Id,
            HireDate = today.AddYears(-1),
            ScheduledTerminationDate = today.AddDays(5),
            ScheduledTerminationKind = TerminationKind.Involuntary,
            ScheduledTerminationReason = "Fin del contrato temporal.",
        };

        db.Employees.AddRange(due, future);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (due.Id, future.Id);
    }

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
