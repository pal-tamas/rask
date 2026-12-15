using System.Runtime.CompilerServices;
using Microsoft.Extensions.Primitives;
using Rask.Core.Routing;

namespace Rask;

/// <summary>
///     Where each page was last shown in this session, its query kept — a list's filters, its sort, its page — so the
///     way back to a list — Cancel, an editor's close, a breadcrumb written with <c>.AsLeft()</c> — leads to it as the reader left it, not to the bare list.
/// </summary>
/// <remarks>
///     One per session: keyed by the session's <see cref="RouteState" />, noted on every move of the address, and gone with
///     the session. The address the reader stands at is no way back: a list's own dialog over it is closed by the list as
///     given.
/// </remarks>
internal sealed class UiListAddresses
{
    private static readonly ConditionalWeakTable<RouteState, UiListAddresses> Sessions = new();

    private readonly Lock _gate = new();
    private readonly Dictionary<string, KeyValuePair<string, StringValues>[]> _last = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly RouteState _route;

    private UiListAddresses(RouteState route)
    {
        _route = route;
        Note();
        route.Changed += (_, _) => Note();
    }

    /// <summary>The session's memory, made on its first ask.</summary>
    internal static UiListAddresses Of(RouteState route) => Sessions.GetValue(route, static session => new UiListAddresses(session));

    /// <summary>Names the query key a list on the page the reader stands at keeps its page under (<c>Ui.Table.PageIn(…)</c>).</summary>
    internal void Paged(string key)
    {
        var path = Key(_route.Path);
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
        var path = Key(_route.Path);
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
            return string.Equals(Key(page.Path), Key(_route.Path), StringComparison.OrdinalIgnoreCase)
                ? page
                : page with { QueryString = RouteUrl.Changed(query, []) };
        }
    }

    private void Note()
    {
        var query = _route.Query.ToArray();
        // An editor's address (/drivers/7/edit) keeps its list's query: the list stands there as the reader left it.
        var editor = EditorRoutes.Read(_route);
        lock (_gate)
        {
            _last[Key(_route.Path)] = query;
            if (editor.Open)
            {
                _last[Key(editor.List)] = query;
            }
        }
    }

    private static string Key(string path) => path.TrimEnd('/');
}
