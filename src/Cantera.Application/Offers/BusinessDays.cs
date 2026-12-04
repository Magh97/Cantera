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
}
