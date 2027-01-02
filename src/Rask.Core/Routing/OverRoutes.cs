using System.Collections.Concurrent;
using Rask.Core.Live;

namespace Rask.Core.Routing;

/// <summary>
///     The addresses of a page that opens over a list (<see cref="OverAttribute{TList}" />): the generator registers it
///     under the list, its template the part after the list's (<c>create</c>, <c>{Id}/update</c>), so the router's chain
///     holds the list and then it, and the list's address is the path with that part taken off.
/// </summary>
internal static class OverRoutes
{
    private static readonly ConcurrentDictionary<Type, Type?> Lists = new();

    /// <summary>The list <paramref name="page" /> opens over, or null for a page that opens over none.</summary>
    internal static Type? ListOf(Type page) =>
        Lists.GetOrAdd(page, static page =>
            page.GetCustomAttributes(inherit: false).OfType<IOverList>().FirstOrDefault()?.List);

    /// <summary>The list's path under <paramref name="path" />, an address of <paramref name="page" />.</summary>
    internal static string ListPath(Type page, string path) =>
        Up(path, RouteRegistry.TryGetLocalTemplate(page, out var template) ? Depth(template) : 0);

    /// <summary>The path of the list the page at <paramref name="route" /> opens over, or null where it opens over none.</summary>
    internal static string? ListPath(RouteState route) =>
        RouteResolver.TryMatch(route.CurrentTable, route.RoutePath, out var chain, out _, out _) && chain.Count > 0 && ListOf(chain[^1]) is not null
            ? ListPath(chain[^1], route.RoutePath)
            : null;

    /// <summary>
    ///     The query of the list <paramref name="path" /> opens over, carried by a link written where the reader stands at
    ///     the list or over it — null when the link is not to a page over a list, or is written elsewhere.
    /// </summary>
    internal static string? Carried(string path, Type? page)
    {
        if (page is null || ListOf(page) is null
            || (LiveRenderContext.Current?.Services?.GetService(typeof(RouteState)) as RouteState ?? Navigator.Current?.Route) is not { } route)
        {
            return null;
        }

        var list = ListPath(page, path).TrimEnd('/');
        var here = route.RoutePath.TrimEnd('/');
        if (!string.Equals(here, list, StringComparison.OrdinalIgnoreCase)
            && !here.StartsWith(list + "/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        LiveRenderContext.CurrentSync?.MarkCurrentReadsAmbientState();
        return RouteUrl.Changed(route.Query, []);
    }

    /// <summary>Back to the list <paramref name="page" /> opens over, at the query the address carries.</summary>
    internal static void Close(Type page)
    {
        var route = Navigator.RequireCurrent().Route;

        // Already gone — the reader followed a link out of it, or a second close of the same submit.
        if (!RouteResolver.TryMatch(route.CurrentTable, route.RoutePath, out var chain, out _, out _) || chain.Count == 0 || chain[^1] != page)
        {
            return;
        }

        // In the flyout's place: back from the list goes where the reader was before it.
        new RouteUrl(ListPath(page, route.RoutePath), RouteUrl.Changed(route.Query, []), ListOf(page)).Go().Replacing();
    }

    private static int Depth(string template) => template.Split('/', StringSplitOptions.RemoveEmptyEntries).Length;

    // The path with its last `count` segments taken off: `/companies/7/update` → `/companies`.
    private static string Up(string path, int count)
    {
        var trimmed = path.TrimEnd('/');
        for (var i = 0; i < count; i++)
        {
            var at = trimmed.LastIndexOf('/');
            trimmed = at <= 0 ? "" : trimmed[..at];
        }

        return trimmed.Length == 0 ? "/" : trimmed;
    }
}
