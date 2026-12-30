using System.Text.Json;
using Microsoft.Extensions.Primitives;

namespace Rask;

/// <summary>One word a list keeps in the page's address: the key of the page's own query parameter, and the value it starts with, which is said by leaving it out.</summary>
internal sealed record TableKey(string Key, object? Initial)
{
    /// <summary>The key of the page's property <paramref name="member" /> names, as the compiler wrote it down.</summary>
    internal static TableKey Of(string member, string step)
    {
        var name = member[(member.LastIndexOf('.') + 1)..].Trim();
        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_'))
        {
            throw new ArgumentException($"Ui.DataTable.{step} takes the page's own query parameters, which say their keys: {step}({(string.Equals(step, "SortIn", StringComparison.Ordinal) ? "Sort, Dir" : "Page")}).", nameof(member));
        }

        return new TableKey(PageBinder.QueryKeyOf(name, out var initial), initial);
    }

    internal KeyValuePair<string, string?> Says(Enum value) =>
        new(Key, Equals(value, Initial ?? Enum.ToObject(value.GetType(), 0)) ? null : JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));

    internal KeyValuePair<string, string?> Says(int value, int plain) => new(Key, value == plain ? null : value.ToString(CultureInfo.InvariantCulture));

    /// <summary>The value the address holds now: two quick presses each start from what it holds by then.</summary>
    internal Enum Read(RouteState route, Enum shown)
    {
        if (!route.Query.TryGetValue(Key, out var text) || StringValues.IsNullOrEmpty(text))
        {
            return (Enum)(Initial ?? Enum.ToObject(shown.GetType(), 0));
        }

        return Enum.TryParse(shown.GetType(), text.ToString(), ignoreCase: true, out var read) ? (Enum)read : shown;
    }
}
