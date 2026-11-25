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
