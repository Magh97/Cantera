using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;

namespace Cantera.UnitTests;

/// <summary>
/// V2-042. The three new kinds as rules, without a database: a temporary request needs a window, an
/// extension prolongs an approved temporary with a later end, a termination names an active employee,
/// its day and its kind, and only the kinds that open a seat become a vacancy.
/// </summary>
public sealed class RequestKindRulesTests
{
    private static readonly DateOnly Start = new(2027, 1, 4);
    private static readonly DateOnly End = new(2027, 4, 4);
    private static readonly string Forty = new('a', 40);

    [Fact]
    public void A_temporary_request_without_its_window_is_refused()
    {
        var request = Unclaimed();

        var noStart = Assert.Throws<DomainException>(() => request.PlanAsTemporary(null, End));
        Assert.Equal("targetStartDate", noStart.Field);

        var noEnd = Assert.Throws<DomainException>(() => request.PlanAsTemporary(Start, null));
        Assert.Equal("temporaryEndDate", noEnd.Field);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_temporary_request_ends_after_it_starts(int days)
    {
        var request = Unclaimed();

        var failure = Assert.Throws<DomainException>(() =>
            request.PlanAsTemporary(Start, Start.AddDays(days)));

        Assert.Equal(ErrorCodes.ValidationFailed, failure.Code);
        Assert.Equal("temporaryEndDate", failure.Field);
    }

    [Fact]
    public void A_temporary_request_keeps_its_window_and_clears_the_other_kinds()
    {
        var request = Unclaimed();
        request.PlanAsReplacement(Guid.CreateVersion7());

        request.PlanAsTemporary(Start, End);

        Assert.Equal(RequestKind.Temporary, request.Kind);
        Assert.Equal(Start, request.TargetStartDate);
        Assert.Equal(End, request.TemporaryEndDate);
        Assert.Null(request.ReplacesEmployeeId);
        Assert.Null(request.ExtendsRequestId);
        Assert.Null(request.TerminatesEmployeeId);
    }

    [Fact]
    public void An_extension_needs_an_approved_temporary_with_an_earlier_end()
    {
        var request = Unclaimed();

        var noId = Assert.Throws<DomainException>(() => request.PlanAsExtension(null, true, End, End.AddMonths(3)));
        Assert.Equal("extendsRequestId", noId.Field);

        var notApproved = Assert.Throws<DomainException>(() =>
            request.PlanAsExtension(Guid.CreateVersion7(), false, End, End.AddMonths(3)));
        Assert.Equal("extendsRequestId", notApproved.Field);

        var noEnd = Assert.Throws<DomainException>(() =>
            request.PlanAsExtension(Guid.CreateVersion7(), true, null, End.AddMonths(3)));
        Assert.Equal("extendsRequestId", noEnd.Field);

        var tooEarly = Assert.Throws<DomainException>(() =>
            request.PlanAsExtension(Guid.CreateVersion7(), true, End, End));
        Assert.Equal("temporaryEndDate", tooEarly.Field);
    }

    [Fact]
    public void An_extension_starts_the_day_after_the_request_it_prolongs()
    {
        var request = Unclaimed();
        var extendedId = Guid.CreateVersion7();

        request.PlanAsExtension(extendedId, true, End, End.AddMonths(3));

        Assert.Equal(RequestKind.Extension, request.Kind);
        Assert.Equal(extendedId, request.ExtendsRequestId);
        Assert.Equal(End.AddDays(1), request.TargetStartDate);
        Assert.Equal(End.AddMonths(3), request.TemporaryEndDate);
        Assert.Null(request.ReplacesEmployeeId);
    }

    [Fact]
    public void A_termination_needs_an_active_employee_its_day_and_its_kind()
    {
        var request = Unclaimed();

        var noEmployee = Assert.Throws<DomainException>(() =>
            request.PlanAsTermination(null, true, End, TerminationKind.Voluntary));
        Assert.Equal("terminatesEmployeeId", noEmployee.Field);

        var inactive = Assert.Throws<DomainException>(() =>
            request.PlanAsTermination(Guid.CreateVersion7(), false, End, TerminationKind.Voluntary));
        Assert.Equal("terminatesEmployeeId", inactive.Field);

        var noDate = Assert.Throws<DomainException>(() =>
            request.PlanAsTermination(Guid.CreateVersion7(), true, null, TerminationKind.Voluntary));
        Assert.Equal("terminationDate", noDate.Field);

        var noKind = Assert.Throws<DomainException>(() =>
            request.PlanAsTermination(Guid.CreateVersion7(), true, End, null));
        Assert.Equal("terminationKind", noKind.Field);
    }

    [Fact]
    public void A_termination_keeps_the_employee_the_day_and_the_kind()
    {
        var request = Unclaimed();
        var employeeId = Guid.CreateVersion7();

        request.PlanAsTermination(employeeId, true, End, TerminationKind.Involuntary);

        Assert.Equal(RequestKind.Termination, request.Kind);
        Assert.Equal(employeeId, request.TerminatesEmployeeId);
        Assert.Equal(End, request.TerminationDate);
        Assert.Equal(TerminationKind.Involuntary, request.TerminationKind);
        Assert.Equal(End, request.TargetStartDate);
        Assert.Null(request.ReplacesEmployeeId);
    }

    [Theory]
    [InlineData(RequestKind.Extension)]
    [InlineData(RequestKind.Termination)]
    public void An_extension_or_a_termination_does_not_become_a_vacancy(RequestKind kind)
    {
        var request = Filed();
        request.PlanAsExtension(Guid.CreateVersion7(), true, End, End.AddMonths(1));

        if (kind == RequestKind.Termination)
        {
            request.PlanAsTermination(Guid.CreateVersion7(), true, End, TerminationKind.Voluntary);
        }

        var failure = Assert.Throws<DomainException>(request.EnsureCanBecomeVacancy);

        Assert.Equal(ErrorCodes.RequestStateInvalid, failure.Code);
        Assert.Equal("kind", failure.Field);
    }

    [Fact]
    public void A_new_a_replacement_and_a_temporary_request_become_a_vacancy()
    {
        var request = Filed();
        request.EnsureCanBecomeVacancy();

        request.PlanAsTemporary(Start, End);
        request.EnsureCanBecomeVacancy();
    }

    [Fact]
    public void A_draft_is_scheduled_in_the_future_and_submitting_clears_the_schedule()
    {
        var request = Filed();
        var now = DateTimeOffset.UtcNow;

        var past = Assert.Throws<DomainException>(() => request.Schedule(now.AddMinutes(-1), now));
        Assert.Equal("sendAt", past.Field);

        request.Schedule(now.AddHours(2), now);
        Assert.Equal(now.AddHours(2), request.ScheduledAt);

        request.Submit();
        Assert.Null(request.ScheduledAt);
        Assert.Equal(RequestStatus.PendingApproval, request.Status);
    }

    [Fact]
    public void Cancelling_a_schedule_needs_a_scheduled_draft()
    {
        var request = Filed();

        var unscheduled = Assert.Throws<DomainException>(request.CancelSchedule);
        Assert.Equal(ErrorCodes.RequestStateInvalid, unscheduled.Code);

        request.Schedule(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
        request.CancelSchedule();
        Assert.Null(request.ScheduledAt);
        Assert.Equal(RequestStatus.Draft, request.Status);
    }

    private static HeadcountRequest Unclaimed() => new()
    {
        TenantId = Guid.CreateVersion7(),
        RequesterId = Guid.CreateVersion7(),
    };

    private static HeadcountRequest Filed()
    {
        var request = Unclaimed();

        request.Capture(1, Forty, 20000m, "Operación", null);
        request.PlanAsNew();
        request.FillPosition(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        return request;
    }
}
