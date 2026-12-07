namespace Cantera.Application.Offers;

/// <summary>
/// OFF-03. Business days are Monday to Friday, counted from the day after the start. A Saturday is
/// not a day the candidate can answer, and an offer that expires on one expires while nobody reads.
/// </summary>
public static class BusinessDays
{
    public static DateOnly Add(DateOnly from, int days)
    {
        if (days < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(days), "Business days are not negative.");
        }

        var date = from;

        for (var added = 0; added < days;)
        {
            date = date.AddDays(1);

            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                added++;
            }
        }

        return date;
    }

    /// <summary>
    /// The days that passed between two dates, counting the weekdays after the first and up to the
    /// second. The same day is zero, which is what a same-day approval and contract means.
    /// </summary>
    public static int Between(DateOnly from, DateOnly to) => Between(from, to, null);

    /// <summary>V2-092. The same count with the organization's holidays taken out.</summary>
    public static int Between(DateOnly from, DateOnly to, IReadOnlySet<DateOnly>? holidays)
    {
        if (to < from)
        {
            throw new ArgumentOutOfRangeException(nameof(to), "The end is not before the start.");
        }

        var date = from;
        var days = 0;

        while (date < to)
        {
            date = date.AddDays(1);

            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
                && (holidays is null || !holidays.Contains(date)))
            {
                days++;
            }
        }

        return days;
    }
}
