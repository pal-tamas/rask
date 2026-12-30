using System.Globalization;
using System.Runtime.CompilerServices;
using Rask.Core.Globalization;
using Rask.Values;

namespace Rask.Core.Forms;

// A day in a TEXT field (`type=text`): shown in the reader's own form and read from any way they type one (DayText), where a
// date input shows the browser's. Over a moment it is the day of it: what is read keeps the moment's time of day, or takes
// the one a time field beside it holds until there is a day to put it on.
internal sealed record ReaderDays(ExpressionAccessor.Accessor? Moment, StrongBox<TimeOnly?>? Waiting) : IFieldNumbers
{
    internal static readonly ReaderDays Alone = new(null, null);

    /// <summary>Whether <paramref name="member" /> holds a day and no time, by itself or in a value object.</summary>
    internal static bool Are(Type member) => Held(member) == typeof(DateOnly);

    /// <summary>Whether <paramref name="member" /> holds a moment.</summary>
    internal static bool AreMoments(Type member) => Held(member) is { } held && (held == typeof(DateTime) || held == typeof(DateTimeOffset));

    private static Type Held(Type member)
    {
        var held = ValueFields.HeldOr(member);
        return Nullable.GetUnderlyingType(held) ?? held;
    }

    /// <summary>The day and the time of what a member holds, on the reader's clocks; none for a value never set.</summary>
    internal static (DateOnly? Day, TimeOnly? Time) Parts(object? value)
    {
        // "2027-01-05" or "2027-01-05T10:30", whatever type it is in.
        var text = Binding.FormatValue(value);
        if (value is null or DateTime { Ticks: 0 } or DateTimeOffset { Ticks: 0 }
            || !DateOnly.TryParseExact(text.AsSpan(0, Math.Min(10, text.Length)), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day == default)
        {
            return (null, null);
        }

        return (day, text.Length > 11 && TimeOnly.TryParse(text.AsSpan(11), CultureInfo.InvariantCulture, out var time) ? time : null);
    }

    /// <summary>A day, and over a moment its time, in the parsers' spelling.</summary>
    internal static string Spell(DateOnly day, TimeOnly? time) =>
        Binding.FormatValue(day) + (time is { } at ? "T" + at.ToString("HH:mm", CultureInfo.InvariantCulture) : "");

    /// <summary>The day in the reader's form.</summary>
    public string Show(object? value) => Parts(value).Day is { } day ? DayText.Show(day, RaskCulture.Current) : "";

    /// <summary>The day read, in the parsers' spelling, or null when it is none.</summary>
    public string? Read(string raw)
    {
        if (DayText.Read(raw, RaskCulture.Current, Clock.Today) is not { } day)
        {
            return null;
        }

        return Spell(day, Moment is null ? null : Parts(Moment.Getter()).Time ?? Waiting?.Value ?? TimeOnly.MinValue);
    }
}
