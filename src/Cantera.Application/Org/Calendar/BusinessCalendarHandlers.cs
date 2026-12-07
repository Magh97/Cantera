using Cantera.Domain.Common;

namespace Cantera.Application.Org.Calendar;

/// <summary>V2-091. One holiday of the organization's working calendar.</summary>
public sealed record BusinessHolidayView(DateOnly Date, string Name);

public sealed record BusinessCalendarView(
    Guid OrganizationId,
    IReadOnlyList<BusinessHolidayView> Holidays,
    DateTimeOffset? UpdatedAt);

public sealed record BusinessHolidayDraft(string? Date, string? Name);

public interface IBusinessCalendarDirectory
{
    Task<BusinessCalendarView> ReadAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<BusinessCalendarView> ReplaceAsync(
        Guid organizationId, IReadOnlyCollection<BusinessHolidayDraft> holidays, CancellationToken cancellationToken);
}

/// <summary>
/// V2-091. The holidays are replaced whole: a calendar edited one day at a time has intermediate
/// states nobody asked for, and the weekend rule is fixed.
/// </summary>
public sealed class BusinessCalendarHandlers(IBusinessCalendarDirectory calendars)
{
    public Task<BusinessCalendarView> ReadAsync(Guid organizationId, CancellationToken cancellationToken) =>
        calendars.ReadAsync(organizationId, cancellationToken);

    public Task<BusinessCalendarView> ReplaceAsync(
        Guid organizationId,
        IReadOnlyCollection<BusinessHolidayDraft>? holidays,
        CancellationToken cancellationToken)
    {
        var drafts = holidays ?? [];
        var dates = new HashSet<DateOnly>();

        foreach (var holiday in drafts)
        {
            if (!DateOnly.TryParse(holiday.Date, out var date))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed, "The holiday needs an ISO date.", field: "date");
            }

            if (!dates.Add(date))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed, "A holiday date appears twice.", field: "date");
            }

            if ((holiday.Name ?? string.Empty).Trim().Length is < 3 or > 120)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed, "The holiday name is 3 to 120 characters.", field: "name");
            }
        }

        return calendars.ReplaceAsync(organizationId, drafts, cancellationToken);
    }
}
