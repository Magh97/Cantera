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
            fundingSource: "OperaciÃ³n",
            targetStartDate: null));

        Assert.Equal(ErrorCodes.ValidationFailed, failure.Code);
        Assert.Equal("justification", failure.Field);
    }

    [Fact]
    public void A_justification_of_forty_characters_is_enough_and_is_trimmed()
    {
        var request = Unclaimed();

        request.Capture(1, $"  {Forty}  ", 20000m, "  OperaciÃ³n  ", null);

        Assert.Equal(Forty, request.Justification);
        Assert.Equal("OperaciÃ³n", request.FundingSource);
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
            request.Capture(headcount, Forty, 20000m, "OperaciÃ³n", null));

        Assert.Equal("headcount", failure.Field);
    }

    [Fact]
    public void A_budget_of_zero_is_refused()
    {
        var request = Unclaimed();

        var failure = Assert.Throws<DomainException>(() =>
            request.Capture(1, Forty, 0m, "OperaciÃ³n", null));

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

    [Fact]
    public void A_draft_is_submitted_once_and_a_second_time_is_a_state_conflict()
    {
        var request = Filed();

        request.Submit();
        Assert.Equal(RequestStatus.PendingApproval, request.Status);

        var failure = Assert.Throws<DomainException>(request.Submit);

        Assert.Equal(ErrorCodes.RequestStateInvalid, failure.Code);
        Assert.Equal("status", failure.Field);
    }

    [Fact]
    public void The_first_level_keeps_the_request_pending_and_the_last_closes_it()
    {
        var request = Filed();
        request.Submit();

        request.RecordApproval(1, 2);
        Assert.Equal(RequestStatus.PendingApproval, request.Status);

        request.RecordApproval(2, 2);
        Assert.Equal(RequestStatus.Approved, request.Status);
    }

    [Fact]
    public void A_three_level_chain_closes_only_at_its_last_level()
    {
        var request = Filed();
        request.Submit();

        request.RecordApproval(1, 3);
        request.RecordApproval(2, 3);
        Assert.Equal(RequestStatus.PendingApproval, request.Status);

        request.RecordApproval(3, 3);
        Assert.Equal(RequestStatus.Approved, request.Status);
    }

    [Fact]
    public void A_decision_on_a_draft_is_refused()
    {
        var request = Filed();

        var failure = Assert.Throws<DomainException>(() => request.RecordApproval(1, 2));

        Assert.Equal(ErrorCodes.RequestStateInvalid, failure.Code);
    }

    [Fact]
    public void A_rejection_needs_ten_characters_and_moves_the_request_to_rejected()
    {
        var request = Filed();
        request.Submit();

        var shortReason = Assert.Throws<DomainException>(() => request.RecordRejection("muy corto"));
        Assert.Equal(ErrorCodes.RejectionReasonRequired, shortReason.Code);
        Assert.Equal(RequestStatus.PendingApproval, request.Status);

        request.RecordRejection("Sin presupuesto para este trimestre");
        Assert.Equal(RequestStatus.Rejected, request.Status);
    }

    [Fact]
    public void A_rejected_request_is_resubmitted_into_the_next_round()
    {
        var request = Filed();
        request.Submit();
        request.RecordRejection("Sin presupuesto para este trimestre");

        request.Submit();

        Assert.Equal(RequestStatus.PendingApproval, request.Status);
        Assert.Equal((short)2, request.ApprovalRound);
    }

    [Fact]
    public void Only_a_pending_or_approved_request_is_cancelled()
    {
        var draft = Filed();
        var onDraft = Assert.Throws<DomainException>(() => draft.Cancel("Ya no hace falta", hasVacancy: false));
        Assert.Equal(ErrorCodes.RequestStateInvalid, onDraft.Code);

        var approved = Filed();
        approved.Submit();
        approved.RecordApproval(1, 2);
        approved.RecordApproval(2, 2);

        approved.Cancel("La direcciÃ³n cambiÃ³ de plan", hasVacancy: false);
        Assert.Equal(RequestStatus.Cancelled, approved.Status);
    }

    [Fact]
    public void A_cancellation_without_a_reason_is_refused()
    {
        var request = Filed();
        request.Submit();

        var failure = Assert.Throws<DomainException>(() => request.Cancel("   ", hasVacancy: false));

        Assert.Equal(ErrorCodes.ValidationFailed, failure.Code);
        Assert.Equal("reason", failure.Field);
        Assert.Equal(RequestStatus.PendingApproval, request.Status);
    }

    [Fact]
    public void A_request_that_became_a_vacancy_cannot_be_cancelled()
    {
        var request = Filed();
        request.Submit();
        request.RecordApproval(1, 2);
        request.RecordApproval(2, 2);

        var failure = Assert.Throws<DomainException>(() => request.Cancel("Ya no", hasVacancy: true));

        Assert.Equal(ErrorCodes.RequestStateInvalid, failure.Code);
        Assert.Equal(RequestStatus.Approved, request.Status);
    }

    private static HeadcountRequest Unclaimed() => new() { TenantId = Guid.CreateVersion7(), RequesterId = Guid.CreateVersion7() };

    /// <summary>A request that has everything, so the state machine is the only thing under test.</summary>
    private static HeadcountRequest Filed()
    {
        var positionId = Guid.CreateVersion7();
        var request = Unclaimed();

        request.Capture(1, Forty, 20000m, "OperaciÃ³n", null);
        request.PlanAsNew();
        request.FillPosition(positionId, Guid.CreateVersion7(), Guid.CreateVersion7());

        return request;
    }
}
