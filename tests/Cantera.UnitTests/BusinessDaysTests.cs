using Cantera.Application.Offers;

namespace Cantera.UnitTests;

/// <summary>
/// V2-092. Business days skip the weekend and, when the organization declares them, its holidays;
/// the same day is zero.
/// </summary>
public sealed class BusinessDaysTests
{
    [Fact]
    public void A_weekend_between_two_days_counts_only_the_weekday()
    {
        Assert.Equal(1, BusinessDays.Between(new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 7)));
    }

    [Fact]
    public void A_holiday_leaves_the_count_like_the_weekend()
    {
        var holidays = new HashSet<DateOnly> { new(2026, 12, 25) };

        Assert.Equal(1, BusinessDays.Between(
            new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 28), holidays));
    }

    [Fact]
    public void The_same_day_is_zero_and_a_backwards_range_is_refused()
    {
        Assert.Equal(0, BusinessDays.Between(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BusinessDays.Between(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 4)));
    }
}
