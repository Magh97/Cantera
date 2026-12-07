using Cantera.Domain.Common;

namespace Cantera.Domain.Org;

/// <summary>
/// ORG-07 and ORG-11 as rules instead of hopes: the number and the name are required, the
/// email is normalised because two addresses that differ only in case are one address, and
/// nobody reports to themselves.
///
/// The employee number is immutable after registration: it is how payroll and the client's
/// own records name a person, and a number that changes is a number that stops matching
/// last month's report.
/// </summary>
public sealed partial class Employee
{
    public void Register(string employeeNumber, string fullName, string? workEmail, DateOnly hireDate)
    {
        var number = (employeeNumber ?? string.Empty).Trim();
        if (number.Length is 0 or > 20)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The employee number is required, up to 20 characters.", field: "employeeNumber");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The full name is required.", field: "fullName");
        }

        if (hireDate == default)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The hire date is required.", field: "hireDate");
        }

        EmployeeNumber = number;
        FullName = fullName.Trim();
        WorkEmail = NormalizeEmail(workEmail);
        HireDate = hireDate;
    }

    public void UpdateContact(string fullName, string? workEmail)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The full name is required.", field: "fullName");
        }

        FullName = fullName.Trim();
        WorkEmail = NormalizeEmail(workEmail);
    }

    /// <summary>The unit follows the position: an employee is not in a unit their chair is not in.</summary>
    public void AssignTo(Guid positionId, Guid unitId)
    {
        if (positionId == Guid.Empty)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The position is required.", field: "positionId");
        }

        if (unitId == Guid.Empty)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The unit is required.", field: "unitId");
        }

        PositionId = positionId;
        UnitId = unitId;
    }

    /// <summary>
    /// The direct manager override. Null means "derive it from the reporting line", which is a
    /// valid answer, not a missing one.
    /// </summary>
    public void AssignManager(Guid? managerId)
    {
        if (managerId == Id)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "An employee cannot be their own manager.", field: "managerId");
        }

        ManagerId = managerId;
    }

    /// <summary>
    /// ORG-08. A termination is a fact with a date and a reason, and it is final: this record has
    /// one, not many. The date cannot be in the future — a departure that has not happened is a
    /// resignation letter, not a record — and "today" is passed in by the use case, which knows
    /// the tenant's timezone, because the domain does not read a clock.
    /// </summary>
    /// <summary>
    /// V2-075 and V2-077. A future departure is not a termination yet: it is a date the worker will
    /// honor on its day. The employee stays active until then.
    /// </summary>
    public void ScheduleTermination(TerminationKind kind, DateOnly date, string? reason, DateOnly today)
    {
        if (Status != EmployeeStatus.Active)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "Only an active employee takes a scheduled termination.",
                field: "status");
        }

        if (date == default || date < HireDate)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "The scheduled termination cannot precede the hire date.",
                field: "date");
        }

        if (date < today)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "A scheduled termination cannot be dated before today.",
                field: "date");
        }

        ScheduledTerminationKind = kind;
        ScheduledTerminationDate = date;
        ScheduledTerminationReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    /// <summary>V2-078. The approved departure is withdrawn before its day; the employee stays.</summary>
    public void CancelScheduledTermination()
    {
        if (ScheduledTerminationDate is null)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "The employee has no scheduled termination.",
                field: "status");
        }

        ScheduledTerminationDate = null;
        ScheduledTerminationKind = null;
        ScheduledTerminationReason = null;
    }

    /// <summary>V2-079. The approved departure moves to another day before the current one arrives.</summary>
    public void RescheduleTermination(DateOnly date, string? reason, DateOnly today)
    {
        if (ScheduledTerminationDate is null)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "The employee has no scheduled termination.",
                field: "status");
        }

        if (date == default || date < HireDate || date < today)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "The new date cannot be before the hire date or today.",
                field: "date");
        }

        ScheduledTerminationDate = date;
        ScheduledTerminationReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public void Terminate(TerminationKind kind, DateOnly date, string? reason, DateOnly today)
    {
        if (Status == EmployeeStatus.Terminated)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "This employee already has a termination on record.",
                field: "status");
        }

        if (date == default)
        {
            throw new DomainException(ErrorCodes.TerminationInvalid, "The termination date is required.", field: "date");
        }

        if (date > today)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "A termination cannot be dated in the future.",
                field: "date");
        }

        if (date < HireDate)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "A termination cannot precede the hire date.",
                field: "date");
        }

        var why = (reason ?? string.Empty).Trim();
        if (why.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.TerminationInvalid,
                "A termination needs a reason.",
                field: "reason");
        }

        Status = EmployeeStatus.Terminated;
        TerminationKind = kind;
        TerminationDate = date;
        TerminationReason = why;
    }

    private static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var normalized = email.Trim().ToLowerInvariant();
        var at = normalized.IndexOf('@', StringComparison.Ordinal);

        if (at <= 0 || at == normalized.Length - 1 || normalized.Contains(' ', StringComparison.Ordinal) || normalized.Count(c => c == '@') != 1)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The work email is not a valid address.", field: "workEmail");
        }

        return normalized;
    }
}
