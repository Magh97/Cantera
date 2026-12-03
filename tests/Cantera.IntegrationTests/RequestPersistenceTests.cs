using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-027. The two tables the approval module is built on, with the rules that make them worth
/// having: a replacement names somebody who has actually left, a new request names nobody, and an
/// approval exists once per level per round. The first rule spans two tables, so it is a trigger;
/// a check constraint can only read the row being written.
/// </summary>
public sealed class RequestPersistenceTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public RequestPersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_replacement_that_names_an_employee_still_on_the_roster_is_refused()
    {
        var seed = await SeedAsync("act");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.HeadcountRequests.Add(Replacement(seed, seed.ActiveEmployeeId));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        var raised = Assert.IsType<PostgresException>(failure.InnerException);
        // The trigger names the rule it is enforcing, so a caller can tell this refusal from any
        // other check violation without parsing the sentence.
        Assert.Equal("headcount_request_replacement_terminated", raised.ConstraintName);
        Assert.Equal(PostgresErrorCodes.CheckViolation, raised.SqlState);
    }

    [Fact]
    public async Task A_replacement_that_names_somebody_who_left_is_stored_complete()
    {
        var seed = await SeedAsync("left");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var request = Replacement(seed, seed.TerminatedEmployeeId);
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var loaded = await read.HeadcountRequests.AsNoTracking().SingleAsync(candidate => candidate.Id == request.Id);

        Assert.Equal(RequestKind.Replacement, loaded.Kind);
        Assert.Equal(RequestStatus.Draft, loaded.Status);
        Assert.Equal((short)1, loaded.ApprovalRound);
        Assert.Equal(seed.TerminatedEmployeeId, loaded.ReplacesEmployeeId);
        Assert.Equal(18500.5m, loaded.BudgetMonthly);
        Assert.Null(loaded.OnBehalfOfEmployeeId);
    }

    [Fact]
    public async Task A_new_request_cannot_name_who_it_replaces()
    {
        var seed = await SeedAsync("new");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var request = Replacement(seed, null);
        request.Kind = RequestKind.New;
        request.ReplacesEmployeeId = seed.TerminatedEmployeeId;
        db.HeadcountRequests.Add(request);

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Contains("headcount_request_new_names_nobody", failure.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_decision_per_level_per_round()
    {
        var seed = await SeedAsync("dup");
        var requestId = await StoreReplacementAsync(seed);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.RequestApprovals.Add(Decision(seed, requestId, round: 1, level: 1));
        await db.SaveChangesAsync();

        db.RequestApprovals.Add(Decision(seed, requestId, round: 1, level: 1));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task A_second_round_may_decide_the_same_level_again()
    {
        var seed = await SeedAsync("round");
        var requestId = await StoreReplacementAsync(seed);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var first = Decision(seed, requestId, round: 1, level: 1);
        first.Decision = ApprovalDecision.Rejected;
        first.Reason = "Presupuesto congelado";

        db.RequestApprovals.AddRange(first, Decision(seed, requestId, round: 2, level: 1));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var approvals = await read.RequestApprovals
            .AsNoTracking()
            .Where(approval => approval.RequestId == requestId)
            .OrderBy(approval => approval.Round)
            .ToListAsync();

        Assert.Equal(2, approvals.Count);
        Assert.Equal(ApprovalDecision.Rejected, approvals[0].Decision);
        Assert.Equal("Presupuesto congelado", approvals[0].Reason);
        Assert.Equal(ApprovalDecision.Approved, approvals[1].Decision);
    }

    [Fact]
    public async Task A_request_without_either_person_is_fine_and_the_same_person_twice_is_not()
    {
        var seed = await SeedAsync("two");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        // The shape of every new-position request: nobody replaced, nobody on whose behalf. A
        // null-safe inequality would refuse this row, which is the trap the operator hides.
        var plain = Replacement(seed, null);
        plain.Kind = RequestKind.New;
        db.HeadcountRequests.Add(plain);
        await db.SaveChangesAsync();

        var twice = Replacement(seed, seed.TerminatedEmployeeId);
        twice.OnBehalfOfEmployeeId = seed.TerminatedEmployeeId;
        db.HeadcountRequests.Add(twice);

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Contains("headcount_request_two_employees", failure.InnerException!.Message, StringComparison.Ordinal);
    }

    private async Task<Guid> StoreReplacementAsync(Seed seed)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var request = Replacement(seed, seed.TerminatedEmployeeId);
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return request.Id;
    }

    private RequestApproval Decision(Seed seed, Guid requestId, short round, short level) => new()
    {
        TenantId = _fixture.Acme.Id,
        RequestId = requestId,
        Round = round,
        Level = level,
        Decision = ApprovalDecision.Approved,
        ActorId = seed.RequesterId,
        RoleAtDecision = "administrator",
    };

    private HeadcountRequest Replacement(Seed seed, Guid? replaces) => new()
    {
        TenantId = _fixture.Acme.Id,
        Kind = RequestKind.Replacement,
        UnitId = seed.UnitId,
        TemplateId = seed.TemplateId,
        PositionId = seed.PositionId,
        Headcount = 1,
        TargetStartDate = new DateOnly(2026, 3, 1),
        Justification = "La titular renunció y el puesto sigue en la estructura",
        BudgetMonthly = 18500.5m,
        FundingSource = "Presupuesto de operación",
        ReplacesEmployeeId = replaces,
        RequesterId = seed.RequesterId,
    };

    private async Task<Seed> SeedAsync(string suffix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var unit = new OrgUnit { TenantId = _fixture.Acme.Id, Code = $"REQ-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"REQ-{suffix}-P",
            Title = $"Puesto {suffix}",
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Cubrir el puesto",
            Description = "Descripción del puesto",
            SalaryMin = 15000m,
            SalaryMax = 22000m,
        };
        db.JobTemplates.Add(template);

        var requester = await db.UserAccounts.SingleAsync(account => account.Email == "ana@acme.test");

        var active = new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = $"REQ-{suffix}-A",
            FullName = $"Sigue aquí {suffix}",
            PositionId = position.Id,
            UnitId = unit.Id,
            HireDate = new DateOnly(2021, 6, 1),
        };

        var left = new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = $"REQ-{suffix}-T",
            FullName = $"Ya se fue {suffix}",
            PositionId = position.Id,
            UnitId = unit.Id,
            HireDate = new DateOnly(2019, 2, 4),
            Status = EmployeeStatus.Terminated,
            TerminationKind = TerminationKind.Voluntary,
            TerminationDate = new DateOnly(2026, 1, 31),
        };

        db.Employees.AddRange(active, left);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(unit.Id, position.Id, template.Id, requester.Id, active.Id, left.Id);
    }

    private sealed record Seed(
        Guid UnitId,
        Guid PositionId,
        Guid TemplateId,
        Guid RequesterId,
        Guid ActiveEmployeeId,
        Guid TerminatedEmployeeId);
}
