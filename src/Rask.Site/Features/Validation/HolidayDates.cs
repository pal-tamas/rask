using Rask.Values;

namespace Rask.Site.Features;

// The days of a holiday: a DateRange, so a last day before the first is refused under the last day by the base, and a
// rule of its own on top — two weeks at most, said under the last day too.
public sealed partial record HolidayDates : DateRange
{
    public const int MostDays = 14;

    protected override IEnumerable<Problem> Rules()
    {
        if (Days > MostDays)
        {
            yield return Problem.At(To, $"A holiday is {MostDays} days at most.");
        }
    }
}
