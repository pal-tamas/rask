using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask;

/// <summary>The page's own address, as the kit's lists write it: a link keeps every other member of the query and drops the page.</summary>
internal static class KitAddress
{
    /// <summary>The members a list's own controls write: sort, its direction and the page. <c>edit</c> is a window's, kept from older addresses.</summary>
    private static readonly string[] Own = ["sort", "dir", "page", "edit"];

    /// <summary>The address of the page being drawn, or <c>null</c> where no page is (a part drawn on its own).</summary>
    internal static RouteState? Route => LiveRenderContext.Current?.Services?.GetService<RouteState>();

    /// <summary>The member a list's key names, without the brackets a list is written with: <c>company[]</c> is <c>company</c>.</summary>
    internal static string Member(string key) => key.EndsWith("[]", StringComparison.Ordinal) ? key[..^2] : key;

    /// <summary>
    ///     Whether the address holds a member besides sort, dir, page and a window's. Only the words of an empty list change on it
    ///     ("nothing matches" for "nothing yet"), so a member that is no filter at all, a tab, costs a wrong sentence and no more.
    /// </summary>
    internal static bool HoldsFilter(RouteState? route) =>
        route is not null && route.Query.Any(pair => !Own.Contains(Member(pair.Key), StringComparer.OrdinalIgnoreCase) && !StringValues.IsNullOrEmpty(pair.Value) && pair.Value.Any(static v => v is { Length: > 0 }));

    /// <summary>The address with <paramref name="keys" /> let go, as a single member and as a list, and the page dropped.</summary>
    internal static RouteUrl Without(RouteState route, IEnumerable<string> keys) =>
        keys.Aggregate(route.With("page", null), static (address, key) => address.With(key, null).With(key + "[]", null));
}
