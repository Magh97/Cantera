using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;

namespace Cantera.UnitTests;

/// <summary>
/// JOB-05 and JOB-06 as a state machine: paused blocks, resumed reopens, a close is filled or
/// abandoned, and no close happens over an application still waiting for an answer.
/// </summary>
public sealed class VacancyRulesTests
{
    [Fact]
    public void Pausing_and_resuming_walk_the_two_states()
    {
        var vacancy = Open();

        vacancy.Pause();
        Assert.Equal(VacancyStatus.Paused, vacancy.Status);

        vacancy.Resume(requestStillApproved: true);
        Assert.Equal(VacancyStatus.Open, vacancy.Status);
    }

    [Fact]
    public void A_vacancy_is_not_paused_twice_nor_resumed_from_open()
    {
        var paused = Open();
        paused.Pause();

        Assert.Equal(ErrorCodes.VacancyStateInvalid, Assert.Throws<DomainException>(paused.Pause).Code);
        Assert.Equal(ErrorCodes.VacancyStateInvalid, Assert.Throws<DomainException>(() => Open().Resume(true)).Code);
    }

    [Fact]
    public void A_paused_vacancy_whose_request_was_cancelled_does_not_reopen()
    {
        var vacancy = Open();
        vacancy.Pause();

        var failure = Assert.Throws<DomainException>(() => vacancy.Resume(requestStillApproved: false));

        Assert.Equal(ErrorCodes.VacancyStateInvalid, failure.Code);
        Assert.Equal(VacancyStatus.Paused, vacancy.Status);
    }

    [Fact]
    public void Closing_as_filled_needs_every_place_taken()
    {
        var vacancy = Open();

        var failure = Assert.Throws<DomainException>(() => vacancy.CloseFilled(activeApplications: 0));

        Assert.Equal(ErrorCodes.VacancyStateInvalid, failure.Code);
        Assert.Equal("openings", failure.Field);

        vacancy.ChangeOpenings(0);
        vacancy.CloseFilled(activeApplications: 0);

        Assert.Equal(VacancyStatus.ClosedFilled, vacancy.Status);
    }

    [Fact]
    public void Closing_as_abandoned_needs_a_reason()
    {
        var vacancy = Open();

        var withoutReason = Assert.Throws<DomainException>(() => vacancy.CloseAbandoned("  ", 0));
        Assert.Equal("reason", withoutReason.Field);

        vacancy.CloseAbandoned("El cliente congeló la contratación", 0);

        Assert.Equal(VacancyStatus.ClosedAbandoned, vacancy.Status);
        Assert.Equal("El cliente congeló la contratación", vacancy.ClosedReason);
    }

    [Fact]
    public void An_active_application_stops_both_closes()
    {
        var filled = Open();
        filled.ChangeOpenings(0);
        var withApplications = Assert.Throws<DomainException>(() => filled.CloseFilled(activeApplications: 2));

        Assert.Equal(ErrorCodes.VacancyStateInvalid, withApplications.Code);
        Assert.Equal("applications", withApplications.Field);
        Assert.Contains("2", withApplications.Message, StringComparison.Ordinal);

        var abandoned = Open();
        var alsoBlocked = Assert.Throws<DomainException>(() =>
            abandoned.CloseAbandoned("El cliente cambió de plan", activeApplications: 1));

        Assert.Equal("applications", alsoBlocked.Field);
    }

    [Fact]
    public void A_closed_vacancy_is_not_edited()
    {
        var vacancy = Open();
        vacancy.CloseAbandoned("Ya no", 0);

        var failure = Assert.Throws<DomainException>(() => vacancy.ChangeVisibility(VacancyVisibility.Internal));

        Assert.Equal(ErrorCodes.VacancyStateInvalid, failure.Code);
        Assert.Equal("status", failure.Field);
    }

    [Fact]
    public void Openings_cannot_drop_below_the_people_already_hired()
    {
        var vacancy = Open();
        vacancy.FilledCount = 2;

        var failure = Assert.Throws<DomainException>(() => vacancy.ChangeOpenings(1));

        Assert.Equal(ErrorCodes.ValidationFailed, failure.Code);
        Assert.Equal("openings", failure.Field);
    }

    private static Vacancy Open() => new()
    {
        TenantId = Guid.CreateVersion7(),
        RequestId = Guid.CreateVersion7(),
        TemplateId = Guid.CreateVersion7(),
        TemplateVersion = 1,
        UnitId = Guid.CreateVersion7(),
        PositionId = Guid.CreateVersion7(),
        Openings = 2,
    };
}
