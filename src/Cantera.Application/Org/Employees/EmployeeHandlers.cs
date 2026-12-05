using Cantera.Application.Abstractions;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Org;

namespace Cantera.Application.Org.Employees;

public sealed record EmployeeView(
    Guid Id,
    string EmployeeNumber,
    string FullName,
    string? WorkEmail,
    Guid PositionId,
    Guid UnitId,
    Guid? ManagerId,
    DateOnly HireDate,
    EmployeeStatus Status,
    DateOnly? TerminationDate,
    TerminationKind? TerminationKind,
    string? TerminationReason,
    IReadOnlyList<EmployeeHistoryView> History)
{
    public static EmployeeView From(Employee employee) => new(
        employee.Id,
        employee.EmployeeNumber,
        employee.FullName,
        employee.WorkEmail,
        employee.PositionId,
        employee.UnitId,
        employee.ManagerId,
        employee.HireDate,
        employee.Status,
        employee.TerminationDate,
        employee.TerminationKind,
        employee.TerminationReason,
        []);
}

/// <summary>ORG-13. One position or unit change, with the values on both sides and who did it.</summary>
public sealed record EmployeeHistoryView(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid? ActorId,
    string? ActorRole,
    string? ActorName,
    Guid? FromPositionId,
    string? FromPosition,
    Guid? FromUnitId,
    string? FromUnit,
    Guid? ToPositionId,
    string? ToPosition,
    Guid? ToUnitId,
    string? ToUnit);

/// <summary>
/// The roster's persistence. Occupancy is a question to the store because the answer is a
/// count, and the count is what makes a single-headcount position refuse a second holder.
/// </summary>
public interface IEmployeeDirectory
{
    Task<IReadOnlyList<Employee>> ListAsync(
        Guid? positionId, Guid? unitId, EmployeeStatus? status, CancellationToken cancellationToken);

    Task<Employee?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The number is how an import recognises a row that already exists.</summary>
    Task<Employee?> FindByNumberAsync(string employeeNumber, CancellationToken cancellationToken);

    Task<int> CountActiveInPositionAsync(Guid positionId, Guid? excludingEmployeeId, CancellationToken cancellationToken);

    Task<Employee> AddAsync(Employee employee, CancellationToken cancellationToken);

    Task UpdateAsync(Employee employee, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmployeeHistoryView>> HistoryAsync(Guid employeeId, CancellationToken cancellationToken);

    /// <summary>
    /// ORG-08 and AUD-01. The change and its audit entry are one transaction, written here and not
    /// by the use case: an employee that left without an entry is a gap in the evidence, and an
    /// entry for a termination that rolled back is a lie.
    /// </summary>
    Task<Employee> TerminateAsync(Employee employee, CancellationToken cancellationToken);
}

public sealed record CreateEmployeeCommand(
    string? EmployeeNumber,
    string? FullName,
    string? WorkEmail,
    Guid PositionId,
    Guid? UnitId,
    Guid? ManagerId,
    DateOnly HireDate);

/// <summary>
/// ORG-07 and ORG-11. Adding a person resolves the chair first: the position must exist, its
/// unit is the employee's unit, a single-headcount chair with a holder refuses the second
/// person, and the number is unique per tenant — the unique index says so, and the index's
/// refusal becomes a code the client can show.
/// </summary>
public sealed class CreateEmployeeHandler(
    IEmployeeDirectory employees,
    IPositionDirectory positions,
    IUnitDirectory units,
    ICurrentTenant currentTenant)
{
    public async Task<EmployeeView> HandleAsync(CreateEmployeeCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An employee is created inside a tenant; none is bound.");

        var position = await positions.FindAsync(command.PositionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The position does not exist.", field: "positionId");

        if (!position.Active)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The position is retired; nobody can be assigned to it.", field: "positionId");
        }

        if (command.UnitId is { } askedUnit && askedUnit != position.UnitId)
        {
            if (await units.FindAsync(askedUnit, cancellationToken) is null)
            {
                throw new DomainException(ErrorCodes.NotFound, "The unit does not exist.", field: "unitId");
            }

            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The unit must be the one the position belongs to.",
                field: "unitId");
        }

        if (position.SingleHeadcount && await employees.CountActiveInPositionAsync(position.Id, null, cancellationToken) > 0)
        {
            throw new DomainException(ErrorCodes.PositionOccupied, "The position already has an active holder.", field: "positionId");
        }

        var employee = new Employee { TenantId = tenantId };
        employee.Register(
            command.EmployeeNumber ?? string.Empty,
            command.FullName ?? string.Empty,
            command.WorkEmail,
            command.HireDate);
        employee.AssignTo(position.Id, position.UnitId);

        if (command.ManagerId is { } managerId)
        {
            if (await employees.FindAsync(managerId, cancellationToken) is null)
            {
                throw new DomainException(ErrorCodes.NotFound, "The manager does not exist.", field: "managerId");
            }

            employee.AssignManager(managerId);
        }

        var saved = await employees.AddAsync(employee, cancellationToken);

        return EmployeeView.From(saved);
    }
}

public sealed record UpdateEmployeeCommand(
    Guid Id,
    Primitives.Patch<string> FullName,
    Primitives.Patch<string?> WorkEmail,
    Primitives.Patch<Guid> PositionId,
    Primitives.Patch<Guid?> ManagerId);

/// <summary>
/// ORG-07. The number is not here on purpose: it identifies the person across the client's
/// records. Moving a position carries the unit with it, and an explicit null manager means
/// "derive it from the line", not "leave it".
/// </summary>
public sealed class UpdateEmployeeHandler(
    IEmployeeDirectory employees,
    IPositionDirectory positions)
{
    public async Task<EmployeeView> HandleAsync(UpdateEmployeeCommand command, CancellationToken cancellationToken)
    {
        var employee = await employees.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The employee does not exist.");

        if (command.FullName.IsSet || command.WorkEmail.IsSet)
        {
            employee.UpdateContact(
                command.FullName.IsSet ? command.FullName.Value : employee.FullName,
                command.WorkEmail.IsSet ? command.WorkEmail.Value : employee.WorkEmail);
        }

        if (command.PositionId.IsSet)
        {
            var position = await positions.FindAsync(command.PositionId.Value, cancellationToken)
                ?? throw new DomainException(ErrorCodes.NotFound, "The position does not exist.", field: "positionId");

            if (!position.Active)
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "The position is retired; nobody can be moved into it.", field: "positionId");
            }

            if (position.Id != employee.PositionId && position.SingleHeadcount &&
                await employees.CountActiveInPositionAsync(position.Id, employee.Id, cancellationToken) > 0)
            {
                throw new DomainException(ErrorCodes.PositionOccupied, "The position already has an active holder.", field: "positionId");
            }

            employee.AssignTo(position.Id, position.UnitId);
        }

        if (command.ManagerId.IsSet)
        {
            var managerId = command.ManagerId.Value;

            if (managerId is { } id && await employees.FindAsync(id, cancellationToken) is null)
            {
                throw new DomainException(ErrorCodes.NotFound, "The manager does not exist.", field: "managerId");
            }

            employee.AssignManager(managerId);
        }

        await employees.UpdateAsync(employee, cancellationToken);

        return EmployeeView.From(employee);
    }
}

public sealed record TerminateEmployeeCommand(
    Guid Id,
    string? Kind,
    DateOnly Date,
    string? Reason);

/// <summary>
/// ORG-08. The date comes from the client and "today" from the tenant's timezone, not from the
/// server's clock: a termination entered at eight in the evening in Mexico City is dated today,
/// and refusing it because UTC already rolled over would be a bug the user cannot explain.
/// </summary>
public sealed class TerminateEmployeeHandler(
    IEmployeeDirectory employees,
    ITenantSettings settings,
    IClock clock)
{
    public async Task<EmployeeView> HandleAsync(TerminateEmployeeCommand command, CancellationToken cancellationToken)
    {
        var employee = await employees.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The employee does not exist.");

        var current = await settings.ReadAsync(cancellationToken);
        var today = TodayIn(current.Timezone);

        employee.Terminate(ParseKind(command.Kind), command.Date, command.Reason, today);

        var saved = await employees.TerminateAsync(employee, cancellationToken);

        return EmployeeView.From(saved);
    }

    private DateOnly TodayIn(string timezone)
    {
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var found) ? found : TimeZoneInfo.Utc;

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, zone).DateTime);
    }

    private static TerminationKind ParseKind(string? kind) => (kind ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "voluntary" => TerminationKind.Voluntary,
        "involuntary" => TerminationKind.Involuntary,
        _ => throw new DomainException(
            ErrorCodes.TerminationInvalid,
            "The termination type is 'voluntary' or 'involuntary'.",
            field: "kind"),
    };
}

public sealed class GetEmployeeHandler(IEmployeeDirectory employees)
{
    public async Task<EmployeeView> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var employee = await employees.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The employee does not exist.");

        var history = await employees.HistoryAsync(id, cancellationToken);

        return EmployeeView.From(employee) with { History = history };
    }
}

public sealed class ListEmployeesHandler(IEmployeeDirectory employees)
{
    public async Task<IReadOnlyList<EmployeeView>> HandleAsync(
        Guid? positionId, Guid? unitId, EmployeeStatus? status, CancellationToken cancellationToken)
    {
        var roster = await employees.ListAsync(positionId, unitId, status, cancellationToken);

        return roster.Select(EmployeeView.From).ToList();
    }
}


