using Cantera.Domain.Common;
using Cantera.Domain.Requests;

namespace Cantera.UnitTests;

/// <summary>
/// REQ-03 and REQ-02 as rules, without a database or a request: the justification floor is forty
/// characters and thirty-nine is not enough, the budget is positive, and a replacement without the
/// person who left is refused with the code the contract declares.
/// </summary>
public sealed class HeadcountRequestRulesTests
{
    private static readonly string Forty = new('a', 40);

    [Fact]
    public void A_justification_of_thirty_nine_characters_is_refused()
    {
        var request = Unclaimed();

        var failure = Assert.Throws<DomainException>(() => request.Capture(
            headcount: 1,
            justification: new string('a', 39),
            budgetMonthly: 20000m,
            fundingSource: "Operación",
            targetStartDate: null));

        Assert.Equal(ErrorCodes.ValidationFailed, failure.Code);
        Assert.Equal("justification", failure.Field);
    }

    [Fact]
    public void A_justification_of_forty_characters_is_enough_and_is_trimmed()
    {
        var request = Unclaimed();

        request.Capture(1, $"  {Forty}  ", 20000m, "  Operación  ", null);

        Assert.Equal(Forty, request.Justification);
        Assert.Equal("Operación", request.FundingSource);
        Assert.Equal(RequestKind.New, request.Kind);
        Assert.Equal(RequestStatus.Draft, request.Status);
        Assert.Equal((short)1, request.ApprovalRound);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void A_headcount_outside_one_to_fifty_is_refused(short headcount)
    {
        var request = Unclaimed();

        var failure = Assert.Throws<DomainException>(() =>
            request.Capture(headcount, Forty, 20000m, "Operación", null));

        Assert.Equal("headcount", failure.Field);
    }

    [Fact]
    public void A_budget_of_zero_is_refused()
    {
        var request = Unclaimed();

        var failure = Assert.Throws<DomainException>(() =>
            request.Capture(1, Forty, 0m, "Operación", null));

        Assert.Equal("budgetMonthly", failure.Field);
    }

    [Fact]
    public void A_replacement_without_the_person_who_left_is_refused_with_its_own_code()
    {
        var request = Unclaimed();

        var failure = Assert.Throws<DomainException>(() => request.PlanAsReplacement(null));

        Assert.Equal(ErrorCodes.ReplacementEmployeeRequired, failure.Code);
        Assert.Equal("replacesEmployeeId", failure.Field);
    }

    [Fact]
    public void A_replacement_records_the_person_and_a_new_position_clears_it()
    {
        var request = Unclaimed();
        var employeeId = Guid.CreateVersion7();

        request.PlanAsReplacement(employeeId);

        Assert.Equal(RequestKind.Replacement, request.Kind);
        Assert.Equal(employeeId, request.ReplacesEmployeeId);

        request.PlanAsNew();

        Assert.Equal(RequestKind.New, request.Kind);
        Assert.Null(request.ReplacesEmployeeId);
    }

    [Fact]
    public void A_request_cannot_be_raised_for_the_person_it_replaces()
    {
        var employeeId = Guid.CreateVersion7();
        var request = Unclaimed();
        request.PlanAsReplacement(employeeId);

        var failure = Assert.Throws<DomainException>(() => request.RequestOnBehalfOf(employeeId));

        Assert.Equal("onBehalfOfEmployeeId", failure.Field);
    }

    private static HeadcountRequest Unclaimed() => new() { TenantId = Guid.CreateVersion7(), RequesterId = Guid.CreateVersion7() };
}
