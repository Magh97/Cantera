using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;

namespace Cantera.Application.Vacancies;

public sealed record PauseVacancyCommand(Guid Id, string? Action);

public sealed record CloseVacancyCommand(Guid Id, string? Outcome, string? Reason);

public sealed record UpdateVacancyCommand(
    Guid Id,
    Primitives.Patch<short> Openings,
    Primitives.Patch<DateOnly?> TargetDate,
    Primitives.Patch<string> Visibility);

/// <summary>
/// JOB-05. One route for the two directions, because "unpause" is not a second way to say open. The
/// action is written by the client and not inferred from the state: a request that says "pause" to a
/// paused vacancy must not succeed quietly, or a retry becomes a resume.
/// </summary>
public sealed class PauseVacancyHandler(IVacancyDirectory vacancies, IRequestDirectory requests)
{
    public async Task<VacancyView> HandleAsync(PauseVacancyCommand command, CancellationToken cancellationToken)
    {
        var vacancy = await vacancies.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var action = (command.Action ?? string.Empty).Trim().ToLowerInvariant();

        switch (action)
        {
            case "pause":
                vacancy.Pause();
                break;

            case "resume":
                var request = await requests.FindAsync(vacancy.RequestId, cancellationToken);
                vacancy.Resume(request?.Status == RequestStatus.Approved);
                break;

            default:
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The action is 'pause' or 'resume'.",
                    field: "action");
        }

        return await vacancies.UpdateAsync(vacancy, action, cancellationToken);
    }
}

/// <summary>
/// JOB-05. Closing is filled or abandoned and nothing else: "closed" without saying which is a
/// vacancy nobody can report on. The active applications are supplied by the caller and today that
/// answer is zero, because applications arrive with 0.2.x; the rule is here either way, and a unit
/// test proves the refusal with the fact in hand.
/// </summary>
public sealed class CloseVacancyHandler(IVacancyDirectory vacancies, IRequestDirectory requests)
{
    public async Task<VacancyView> HandleAsync(CloseVacancyCommand command, CancellationToken cancellationToken)
    {
        var vacancy = await vacancies.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        const short activeApplications = 0;

        switch ((command.Outcome ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "filled":
                vacancy.CloseFilled(activeApplications);

                // REQ-09: the search ends when the chairs are taken, and the request says so too.
                var request = await requests.FindAsync(vacancy.RequestId, cancellationToken)
                    ?? throw new DomainException(
                        ErrorCodes.NotFound,
                        "The request behind this vacancy does not exist.",
                        field: "requestId");

                request.MarkFilled();

                return await vacancies.CloseFilledAsync(vacancy, request, cancellationToken);

            case "abandoned":
                vacancy.CloseAbandoned(command.Reason, activeApplications);
                return await vacancies.UpdateAsync(vacancy, "close", cancellationToken);

            default:
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The outcome is 'filled' or 'abandoned'.",
                    field: "outcome");
        }
    }
}

/// <summary>JOB-06 and the edit the state machine allows: openings, target date and visibility.</summary>
public sealed class UpdateVacancyHandler(IVacancyDirectory vacancies)
{
    public async Task<VacancyView> HandleAsync(UpdateVacancyCommand command, CancellationToken cancellationToken)
    {
        var vacancy = await vacancies.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        if (command.Openings.IsSet)
        {
            vacancy.ChangeOpenings(command.Openings.Value);
        }

        if (command.TargetDate.IsSet)
        {
            vacancy.ChangeTargetDate(command.TargetDate.Value);
        }

        if (command.Visibility.IsSet)
        {
            vacancy.ChangeVisibility(ParseVisibility(command.Visibility.Value));
        }

        return await vacancies.UpdateAsync(vacancy, "update", cancellationToken);
    }

    private static VacancyVisibility ParseVisibility(string? visibility) =>
        (visibility ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "external" => VacancyVisibility.External,
            "internal" => VacancyVisibility.Internal,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The visibility is 'internal' or 'external'.",
                field: "visibility"),
        };
}
