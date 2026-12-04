using System.Globalization;
using System.Text.Json;

namespace Rask.Core.Routing;

public static class RouteValueFormatter
{
    public static string Format(object? value) => value is null ? string.Empty : Uri.EscapeDataString(Text(value));

    // A value as text, before the URL encodes it: invariant culture, a bool as true/false, and an enum as its member's
    // name in camelCase (`SortDirection.Descending` → `descending`), as the query keys are.
    internal static string Text(object value) => value switch
    {
        string s => s,
        bool b => b ? "true" : "false",
        Enum e => JsonNamingPolicy.CamelCase.ConvertName(e.ToString()),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };
}
