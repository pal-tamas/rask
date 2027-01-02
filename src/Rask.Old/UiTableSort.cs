using System.Text.Json;
using Microsoft.Extensions.Primitives;
using Rask.Core.Routing;

namespace Rask.Old;

/// <summary>
///     One of a list's two sort parameters as its table keeps it: the page's query key, what the page holds now, and what
///     it was built with — the value named by leaving the key out.
/// </summary>
/// <param name="Key">The query key: <c>sort</c>, <c>dir</c>.</param>
/// <param name="Now">What the page holds now.</param>
/// <param name="Initial">
///     What the page was built with — or, for a table a component other than the page draws, the enum's first member.
/// </param>
internal sealed record UiTableSort(string Key, Enum Now, Enum Initial)
{
    /// <summary>The sort parameter a page's property is: its value, and the name the call site wrote it by.</summary>
    /// <exception cref="ArgumentException">The call site wrote no property's name.</exception>
    internal static UiTableSort Of(Enum value, string member)
    {
        var name = member[(member.LastIndexOf('.') + 1)..].Trim();
        if (name.Length == 0 || !char.IsLetter(name[0]) && name[0] != '_')
        {
            throw new ArgumentException(
                "Ui.Table.SortIn takes the page's own query parameters, which say their keys: SortIn(Sort, Dir).", nameof(member));
        }

        var key = PageBinder.QueryKeyOf(name, out var initial);
        return new UiTableSort(key, value, initial as Enum ?? (Enum)Enum.ToObject(value.GetType(), 0));
    }

    /// <summary>The value the address holds under <see cref="Key" /> now, or the one leaving it out stands for.</summary>
    internal Enum Read(RouteState? route) =>
        route is not null
        && route.Query.TryGetValue(Key, out var text)
        && !StringValues.IsNullOrEmpty(text)
        && Enum.TryParse(Now.GetType(), text.ToString(), ignoreCase: true, out var read)
        && Enum.IsDefined(Now.GetType(), read)
            ? (Enum)read
            : Initial;

    /// <summary>What the address is written with for <paramref name="value" />: nothing for the page's initializer.</summary>
    internal string? Write(Enum value) => Equals(value, Initial) ? null : Word(value);

    /// <summary>A member as the address spells it: its name in camelCase, <c>descending</c>.</summary>
    internal static string Word(Enum value) => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
