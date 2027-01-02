namespace Rask;

/// <summary>What a calendar's member holds, as days: one, several, or a range; and as the text the browser announces it in (rask-calendar.ts).</summary>
internal static class ChosenDays
{
    private const string Iso = "yyyy-MM-dd";

    /// <summary>How days are chosen for a member of <paramref name="type" />.</summary>
    internal static string ModeOf(Type type) => type switch
    {
        _ when typeof(Rask.Values.DateRange).IsAssignableFrom(type) => "range",
        _ when Answers.Several(type) => "multiple",
        _ => "single",
    };

    /// <summary>The days of what is held: a range's first and last.</summary>
    internal static DateOnly[] Of(object? held) => held switch
    {
        Rask.Values.DateRange range => [range.From, range.To],
        IEnumerable<DateOnly> days => [.. days.Order()],
        _ => ReaderDays.Parts(held).Day is { } day ? [day] : [],
    };

    internal static string Write(DateOnly[] days, string mode) => string.Join(string.Equals(mode, "range", StringComparison.Ordinal) ? '/' : ',', days.Select(Text));

    internal static string Text(DateOnly day) => day.ToString(Iso, CultureInfo.InvariantCulture);

    /// <summary>The days in <paramref name="text" />, or null when it is no such text.</summary>
    internal static DateOnly[]? Read(string text, string mode)
    {
        var words = text.Split(string.Equals(mode, "range", StringComparison.Ordinal) ? '/' : ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<DateOnly> days = [];
        foreach (var word in words)
        {
            if (!DateOnly.TryParseExact(word, Iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                return null;
            }

            days.Add(day);
        }

        var fits = mode switch { "range" => days.Count is 0 or 2, "single" => days.Count <= 1, _ => true };
        return fits ? [.. days.Order()] : null;
    }

    /// <summary><paramref name="days" /> as a member of <paramref name="type" /> holds them; <paramref name="before" /> keeps its time of day.</summary>
    internal static object? As(Type type, DateOnly[] days, object? before)
    {
        var holds = Nullable.GetUnderlyingType(type) ?? type;
        if (Answers.Several(type) && holds != typeof(Rask.Values.DateRange))
        {
            return Answers.Of<DateOnly>(type, [.. days.Select(static day => (object?)day)]);
        }

        return (days, holds) switch
        {
            ([], _) => null,
            ([var first, var last], _) when holds == typeof(Rask.Values.DateRange) => new Rask.Values.DateRange(first, last),
            ([var day, ..], _) when holds == typeof(DateOnly) => day,
            // A moment on the reader's clocks, or a value object, made as typed text makes it.
            ([var day, ..], _) => BoundFieldHandlers.TryParseTyped(type, Spelled(type, day, ReaderDays.Parts(before).Time), out var read) ? read : before,
        };
    }

    // A moment keeps its time, or starts at midnight.
    private static string Spelled(Type member, DateOnly day, TimeOnly? time) => ReaderDays.Spell(day, ReaderDays.AreMoments(member) ? time ?? TimeOnly.MinValue : null);
}
