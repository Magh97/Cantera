using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;

namespace Cantera.Application.Vacancies;

/// <summary>How many of a vacancy's applications sit in one stage, so the list can say where they are.</summary>
public sealed record VacancyStageCount(string Key, string Name, short Position, int Count);

public sealed record VacancyListItem(
    Guid Id,
    string Folio,
    Guid RequestId,
    Guid PositionId,
    string PositionTitle,
    string UnitName,
    string Status,
    string Visibility,
    short Openings,
    short FilledCount,
    /// <summary>Every application the vacancy received, whatever its stage: the number the list shows.</summary>
    int ApplicantCount,
    /// <summary>The same applications split by stage, oldest stage first; stages with nobody are absent.</summary>
    IReadOnlyList<VacancyStageCount> StageCounts,
    DateOnly? TargetDate,
    DateTimeOffset CreatedAt,
    /// <summary>
    /// Days since it opened, and null once it closed: the schema records when a vacancy was created
    /// and not when it closed, and a number that keeps growing after the end is a number that lies.
    /// </summary>
    int? DaysOpen);

public sealed record PublicationSummary(
    Guid Id,
    DateTimeOffset PublishedAt,
    string? Url,
    string Status,
    decimal Cost);

/// <summary>
/// What a channel would publish right now, or why it cannot. The refusal travels per channel and not
/// as a failed page: one broken template must not hide the three that work.
/// </summary>
public sealed record ChannelRender(
    string? Title,
    string? Body,
    int? Length,
    int Limit,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record VacancyChannelDetail(
    Guid Id,
    Guid ChannelId,
    string ChannelKey,
    string ChannelName,
    Guid PublicationTemplateId,
    string PublicationTemplateName,
    string TitlePattern,
    string BodyTemplate,
    int CharacterLimit,
    ChannelRender Render,
    IReadOnlyList<PublicationSummary> Publications);

public sealed record VacancyDetail(
    VacancyView Vacancy,
    string PositionTitle,
    string UnitName,
    IReadOnlyList<VacancyChannelDetail> Channels);

/// <summary>
/// JOB-01 and JOB-04, read side. The list answers "what is open and for how long"; the detail
/// answers "where was it announced" with every channel and every record, which is what the screen
/// shows without asking again.
/// </summary>
public sealed class VacancyQueries(
    IVacancyDirectory vacancies,
    IUnitDirectory units,
    OrganizationScopeContext visible,
    IClock clock)
{
    public async Task<IReadOnlyList<VacancyListItem>> ListAsync(
        string? status, Guid? unitId, Guid? cursor, int take, CancellationToken cancellationToken)
    {
        var allowed = await visible.AllowedAsync(cancellationToken);

        return await vacancies.ListVisibleAsync(
            ParseStatus(status), unitId, allowed, clock.UtcNow, cancellationToken,
            cursor, Math.Clamp(take, 1, 200));
    }

    public async Task<VacancyDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = await vacancies.FindDetailAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var allowed = await visible.AllowedAsync(cancellationToken);

        if (allowed is not null)
        {
            var unit = await units.FindAsync(detail.Vacancy.UnitId, cancellationToken);

            if (unit?.OrganizationId is not { } organizationId || !allowed.Contains(organizationId))
            {
                throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");
            }
        }

        return detail;
    }

    private static VacancyStatus? ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        return status.Trim().ToLowerInvariant() switch
        {
            "open" => VacancyStatus.Open,
            "paused" => VacancyStatus.Paused,
            "closed_filled" => VacancyStatus.ClosedFilled,
            "closed_abandoned" => VacancyStatus.ClosedAbandoned,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status filter is one of the vacancy states.",
                field: "status"),
        };
    }
}
