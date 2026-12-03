using Cantera.Domain.Common;
using Cantera.Domain.Org;

namespace Cantera.UnitTests;

/// <summary>
/// ORG-08 as rules: a termination has a type, a date that has already happened and a reason, and
/// it happens once. The use case supplies "today", which is why these tests can date the future
/// without waiting for it.
/// </summary>
public sealed class EmployeeTerminationRulesTests
{
    private static readonly DateOnly Today = new(2026, 6, 30);

    [Fact]
    public void A_termination_records_the_type_the_date_and_the_reason()
    {
        var employee = Hired(new DateOnly(2024, 1, 15));

        employee.Terminate(TerminationKind.Voluntary, new DateOnly(2026, 5, 31), "  Renuncia voluntaria  ", Today);

        Assert.Equal(EmployeeStatus.Terminated, employee.Status);
        Assert.Equal(TerminationKind.Voluntary, employee.TerminationKind);
        Assert.Equal(new DateOnly(2026, 5, 31), employee.TerminationDate);
        Assert.Equal("Renuncia voluntaria", employee.TerminationReason);
    }

    [Fact]
    public void A_date_in_the_future_is_refused()
    {
        var employee = Hired(new DateOnly(2024, 1, 15));

        var failure = Assert.Throws<DomainException>(() =>
            employee.Terminate(TerminationKind.Involuntary, Today.AddDays(1), "Despido", Today));

        Assert.Equal(ErrorCodes.TerminationInvalid, failure.Code);
        Assert.Equal("date", failure.Field);
        Assert.Equal(EmployeeStatus.Active, employee.Status);
    }

    [Fact]
    public void A_date_before_the_hire_date_is_refused()
    {
        var employee = Hired(new DateOnly(2025, 1, 15));

        var failure = Assert.Throws<DomainException>(() =>
            employee.Terminate(TerminationKind.Voluntary, new DateOnly(2024, 12, 31), "Renuncia", Today));

        Assert.Equal("date", failure.Field);
    }

    [Fact]
    public void A_termination_without_a_reason_is_refused()
    {
        var employee = Hired(new DateOnly(2024, 1, 15));

        var failure = Assert.Throws<DomainException>(() =>
            employee.Terminate(TerminationKind.Voluntary, Today, "   ", Today));

        Assert.Equal("reason", failure.Field);
    }

    [Fact]
    public void A_second_termination_is_refused()
    {
        var employee = Hired(new DateOnly(2024, 1, 15));
        employee.Terminate(TerminationKind.Voluntary, Today, "Renuncia", Today);

        var failure = Assert.Throws<DomainException>(() =>
            employee.Terminate(TerminationKind.Involuntary, Today, "Otra vez", Today));

        Assert.Equal("status", failure.Field);
    }

    private static Employee Hired(DateOnly hireDate)
    {
        var employee = new Employee { TenantId = Guid.CreateVersion7() };
        employee.Register("E-001", "Ana Ruiz", null, hireDate);

        return employee;
    }
}
