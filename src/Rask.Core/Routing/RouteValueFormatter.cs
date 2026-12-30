using System.Globalization;
using System.Text.Json;

namespace Rask.Core.Routing;

public static class RouteValueFormatter
{
    public static string Format(object? value) => value switch
    {
        null => string.Empty,
        // Two ISO days, which hold nothing to escape, and the slash a query value keeps as it is.
        Rask.Values.DateRange range => Text(range),
        _ => Uri.EscapeDataString(Text(value)),
    };

    // A value as text, before the URL encodes it: invariant culture, a bool as true/false, and an enum as its member's
    // name in camelCase (`SortDirection.Descending` → `descending`), as the query keys are.
    internal static string Text(object value) => value switch
    {
        string s => s,
        bool b => b ? "true" : "false",
        Enum e => JsonNamingPolicy.CamelCase.ConvertName(e.ToString()),
        // ISO 8601's interval of two days, `2026-11-01/2026-11-30`.
        Rask.Values.DateRange range => Day(range.From) + "/" + Day(range.To),
        // A day and a time as the browser's own fields write them, ISO 8601.
        DateOnly day => Day(day),
        DateTime moment => moment.ToString("s", CultureInfo.InvariantCulture),
        DateTimeOffset moment => moment.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString(time.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
