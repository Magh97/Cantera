namespace Cantera.Application.Org.Calendar;

/// <summary>
/// V2-092. The one function every time metric uses. The holidays are loaded once per scope and
/// cached by organization, so a report over many rows does not query the calendar for each one.
/// </summary>
public interface IWorkingDays
{
    Task<int> BetweenAsync(
        DateOnly fromDate, DateOnly toDate, Guid? organizationId, CancellationToken cancellationToken);
}
