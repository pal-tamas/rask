using System.Runtime.CompilerServices;
using Microsoft.Extensions.Primitives;

namespace Rask.Core.Routing;

/// <summary>
///     Where each page was last shown in this session, its query kept — a list's filters, its sort, its page — so the
///     way back to a list — Cancel, a breadcrumb written with <c>.AsLeft()</c> — leads to it as the reader left it, not to the bare list.
/// </summary>
/// <remarks>
///     One per session: keyed by the session's <see cref="RouteState" />, noted on every move of the address, and gone with
///     the session. The address the reader stands at is no way back: a list's own dialog over it is closed by the list as
///     given.
/// </remarks>
internal sealed class ListAddresses
{
    private static readonly ConditionalWeakTable<RouteState, ListAddresses> Sessions = new();

    private readonly Lock _gate = new();
    private readonly Dictionary<string, KeyValuePair<string, StringValues>[]> _last = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly RouteState _route;

    private ListAddresses(RouteState route)
    {
        _route = route;
        Note();
        route.Changed += (_, _) => Note();
    }

    /// <summary>The session's memory. The router asks for it first, so every page the session shows is in it.</summary>
    internal static ListAddresses Of(RouteState route) => Sessions.GetValue(route, static session => new ListAddresses(session));

    /// <summary>Names the query key a list on the page the reader stands at keeps its page under .</summary>
    internal void Paged(string key)
    {
        var path = Key(_route.RoutePath);
        lock (_gate)
        {
            if (!_pages.TryGetValue(path, out var keys))
            {
                _pages[path] = keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            keys.Add(key);
        }
    }

    /// <summary>
    ///     The page keys of the lists on the page the reader stands at that its address holds: what a move to another
    ///     tab takes out, so the list starts at its first page.
    /// </summary>
    internal string[] PagesHeld()
    {
        var path = Key(_route.RoutePath);
        lock (_gate)
        {
            return _pages.TryGetValue(path, out var keys) ? [.. keys.Where(_route.Query.ContainsKey)] : [];
        }
    }

    /// <summary>Where <paramref name="page" /> was last shown, its query kept; the page as given when it was not shown yet.</summary>
    internal RouteUrl Back(RouteUrl page)
    {
        lock (_gate)
        {
            if (!_last.TryGetValue(Key(page.Path), out var query))
            {
                return page;
            }

            // Where the reader stands is no way back: on the list itself, under a dialog of the app's own, it would be a
            // link to the open dialog, which leaves nothing. The list as given closes it.
            return string.Equals(Key(page.Path), Key(_route.RoutePath), StringComparison.OrdinalIgnoreCase)
                ? page
                : page with { QueryString = RouteUrl.Changed(query, []) };
        }
    }

    private void Note()
    {
        var query = _route.QueryForRouting.ToArray();
        // The address of a page over a list (/drivers/7/update) keeps the list's query: the list stands there as the reader left it.
        var list = OverRoutes.ListPath(_route);
        lock (_gate)
        {
            Keep(_route.RoutePath, query);
            if (list is not null)
            {
                Keep(list, query);
            }
        }
    }

    // A page with nothing in its address goes back bare, as one never shown does: nothing is held for it.
    private void Keep(string path, KeyValuePair<string, StringValues>[] query)
    {
        if (query.Length == 0)
        {
            _last.Remove(Key(path));
        }
        else
        {
            _last[Key(path)] = query;
        }
    }

    private static string Key(string path) => path.TrimEnd('/');
}
