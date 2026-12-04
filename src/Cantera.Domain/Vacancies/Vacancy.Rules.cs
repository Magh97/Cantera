using Cantera.Domain.Common;

namespace Cantera.Domain.Vacancies;

/// <summary>
/// JOB-05 and JOB-06. Lifecycle rules: paused blocks new applications and keeps the pipeline
/// readable; a close is either filled — no openings left — or explicitly abandoned with a reason.
/// Neither close is allowed while an application is still active: a vacancy that closes under
/// somebody's feet leaves a candidate waiting for an answer nobody will give.
/// </summary>
public sealed partial class Vacancy
{
    public const short MinimumOpenings = 0;
    public const short MaximumOpenings = 50;

    public void Pause()
    {
        if (Status != VacancyStatus.Open)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"Only an open vacancy is paused; this one is {VacancyWord.Of(Status)}.",
                field: "status");
        }

        Status = VacancyStatus.Paused;
    }

    /// <summary>The request behind it must still be approved: a cancelled request does not reopen a vacancy.</summary>
    public void Resume(bool requestStillApproved)
    {
        if (Status != VacancyStatus.Paused)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"Only a paused vacancy resumes; this one is {VacancyWord.Of(Status)}.",
                field: "status");
        }

        if (!requestStillApproved)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                "The request behind this vacancy is no longer approved; it cannot reopen.",
                field: "status");
        }

        Status = VacancyStatus.Open;
    }

    /// <summary>Filled means no openings left. A vacancy with places to fill is abandoned or stays open.</summary>
    public void CloseFilled(short activeApplications)
    {
        EnsureClosable(activeApplications);

        if (Openings > 0)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"The vacancy still has {Openings} openings; it cannot close as filled. Close it as abandoned with a reason.",
                field: "openings");
        }

        Status = VacancyStatus.ClosedFilled;
    }

    public void CloseAbandoned(string? reason, short activeApplications)
    {
        EnsureClosable(activeApplications);

        var why = (reason ?? string.Empty).Trim();
        if (why.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                "An abandoned vacancy needs a reason: six months from now somebody will ask.",
                field: "reason");
        }

        ClosedReason = why;
        Status = VacancyStatus.ClosedAbandoned;
    }

    /// <summary>PIP-08. One signed contract takes one chair; the last chair closes the vacancy as filled.</summary>
    public void RegisterHire()
    {
        if (Status is not (VacancyStatus.Open or VacancyStatus.Paused))
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"Only an open or paused vacancy can receive a hire; this one is {VacancyWord.Of(Status)}.",
                field: "status");
        }

        if (Openings <= 0)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid, "The vacancy has no openings left.", field: "openings");
        }

        Openings--;
        FilledCount++;

        if (Openings == 0)
        {
            Status = VacancyStatus.ClosedFilled;
        }
    }

    public void ChangeOpenings(short openings)
    {
        EnsureOpen();

        if (openings is < MinimumOpenings or > MaximumOpenings)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"A vacancy opens between {MinimumOpenings} and {MaximumOpenings} places.",
                field: "openings");
        }

        if (openings < FilledCount)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"{FilledCount} people already filled this vacancy; it cannot offer fewer places.",
                field: "openings");
        }

        Openings = openings;
    }

    public void ChangeTargetDate(DateOnly? targetDate)
    {
        EnsureOpen();
        TargetDate = targetDate;
    }

    public void ChangeVisibility(VacancyVisibility visibility)
    {
        EnsureOpen();
        Visibility = visibility;
    }

    private void EnsureClosable(short activeApplications)
    {
        if (Status is not (VacancyStatus.Open or VacancyStatus.Paused))
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"Only an open or paused vacancy closes; this one is {VacancyWord.Of(Status)}.",
                field: "status");
        }

        if (activeApplications > 0)
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"{activeApplications} applications are still active. Decide or withdraw them before closing; a candidate left waiting is a candidate the client will hear about.",
                field: "applications");
        }
    }

    private void EnsureOpen()
    {
        if (Status is not (VacancyStatus.Open or VacancyStatus.Paused))
        {
            throw new DomainException(
                ErrorCodes.VacancyStateInvalid,
                $"A closed vacancy is not edited; this one is {VacancyWord.Of(Status)}.",
                field: "status");
        }
    }
}

/// <summary>The schema's word for the state, so a message says "closed_filled" and not "ClosedFilled".</summary>
public static class VacancyWord
{
    public static string Of(VacancyStatus status) => status switch
    {
        VacancyStatus.Open => "open",
        VacancyStatus.Paused => "paused",
        VacancyStatus.ClosedFilled => "closed_filled",
        _ => "closed_abandoned",
    };
}
