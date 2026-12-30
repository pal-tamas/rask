namespace Rask;

/// <summary>What a day field asks of the calendar that opens beside it.</summary>
internal sealed record DayPopupAsk
{
    /// <summary>The button that opens it.</summary>
    internal required Component Opener { get; init; }

    /// <summary>The calendar's name for assistive tech.</summary>
    internal required string Name { get; init; }

    /// <summary>The day it opens on.</summary>
    internal DateOnly? Day { get; init; }

    /// <summary>Takes the day picked; null where the picked day was pressed again.</summary>
    internal Func<DateOnly?, Task>? Pick { get; init; }

    /// <summary>The calendar as it was written, with what it says of itself.</summary>
    internal UiCalendar? Written { get; init; }

    /// <summary>Makes a calendar that writes by itself, a range's: it stays open as days are picked.</summary>
    internal Func<Component>? Whole { get; init; }

    /// <summary>Whether no day is no answer, so the day picked stays picked.</summary>
    internal bool Keeps { get; init; }

    /// <summary>The last day on offer.</summary>
    internal DateOnly? Last { get; init; }

    internal Ui.Align Align { get; init; } = Ui.Align.Start;

    internal int Gap { get; init; } = 4;

    internal int Shift { get; init; }
}
