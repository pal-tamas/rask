namespace Rask;

/// <summary>What a calendar is asked to draw.</summary>
internal sealed record CalendarAsk
{
    internal required string Mode { get; init; }

    internal required DateOnly[] Chosen { get; init; }

    internal required DateOnly Today { get; init; }

    internal required CultureInfo Culture { get; init; }

    internal DateOnly? Min { get; init; }

    internal DateOnly? Max { get; init; }

    /// <summary>A day of the month it opens on while nothing is chosen.</summary>
    internal DateOnly? Month { get; init; }

    internal IReadOnlyCollection<DateOnly> Off { get; init; } = [];

    internal int Months { get; init; } = 1;

    internal bool FixedWeeks { get; init; }

    internal bool WeekNumbers { get; init; }

    internal bool OutsideDays { get; init; } = true;

    /// <summary>Whether the month and the year are chosen from lists.</summary>
    internal bool Lists { get; init; }

    /// <summary>Whether the chosen day pressed again stays chosen.</summary>
    internal bool Required { get; init; }

    /// <summary>What the page draws in a day of the month, where it draws more than its number.</summary>
    internal Func<DateOnly, Component?>? DayButton { get; init; }

    /// <summary>The years the list offers: to the limits, and a century back and a decade on where there is none.</summary>
    internal (int First, int Last) Years => (Min?.Year ?? Today.Year - 100, Max?.Year ?? Today.Year + 10);

    internal DateOnly View
    {
        get
        {
            var day = Month ?? (Chosen is [var first, ..] ? first : Today);
            return new DateOnly(day.Year, day.Month, 1);
        }
    }

    internal bool Refuses(DateOnly day) => day < Min || day > Max || Off.Contains(day);
}
