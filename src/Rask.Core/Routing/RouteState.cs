using Microsoft.Extensions.Primitives;
using Rask.Core.Live;

namespace Rask.Core.Routing;

/// <summary>
///     The current location — path plus query string — for the live session, shared by the
///     <see cref="Router" />, <see cref="Navigator" />, and any component that injects it. Scoped
///     per session/circuit. Inject it (<c>public MyPage(RouteState route)</c>) to read the live
///     URL; mutate it through <see cref="Navigator" /> rather than by setting these properties
///     directly so browser history stays in sync.
///     <para>
///         Setting <see cref="Path" /> or <see cref="Query" /> raises <see cref="Changed" /> only
///         when the value actually differs, which is what drives the router to re-match. Components
///         that render off the URL outside the routed page subtree should subscribe to
///         <see cref="Changed" /> in <c>OnMount</c> and unsubscribe in <c>OnUnmount</c>.
///     </para>
/// </summary>
public sealed class RouteState
{
    private readonly RouteTitle _title = new();
    private string _path = "/";
    private IQueryCollection _query = QueryCollection.Empty;
    private Type? _forbidden;

    /// <summary>
    ///     The current path (no query string), always starting with <c>/</c>. Defaults to <c>"/"</c>.
    ///     Setting a new value raises <see cref="Changed" />.
    /// </summary>
    public string Path
    {
        get => _path;
        set
        {
            if (string.Equals(_path, value, StringComparison.Ordinal))
            {
                return;
            }

            _path = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    ///     The current parsed query string. Defaults to an empty collection. Setting a new instance
    ///     raises <see cref="Changed" /> (compared by reference, so reuse the same instance for a
    ///     no-op).
    /// </summary>
    public IQueryCollection Query
    {
        get
        {
            IsQueryRead = true;
            return _query;
        }

        set
        {
            if (ReferenceEquals(_query, value))
            {
                return;
            }

            _query = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The query for the framework's own work, which shows nothing of it; the router hands it to a page's <c>[QueryParam]</c>, which is asked for itself.</summary>
    internal IQueryCollection QueryForRouting => _query;

    /// <summary>
    ///     Whether something read <see cref="Query" />: what such a page shows is not known while it is published. The publish clears it before each page, for a
    ///     browser app has one of these for all of them.
    /// </summary>
    internal bool IsQueryRead { get; set; }

    /// <summary>
    ///     What the current page is called — its <see cref="Component.PageTitle" /> — or <c>null</c> when it
    ///     declares none: <c>route.Title is { } t ? Ui.BreadcrumbsItem[t] : null</c>.
    /// </summary>
    /// <remarks>
    ///     A component that reads it while rendering renders again when it changes — in the same render, so
    ///     the first HTML and a navigation's frame already carry the new one — and not otherwise. A page with no title of its
    ///     own takes the nearest layout's above it. A change does not raise <see cref="Changed" />.
    /// </remarks>
    public string? Title => _title.Read();

    /// <summary>
    ///     Raised whenever <see cref="Path" /> or <see cref="Query" /> changes. Subscribe in
    ///     <c>OnMount</c> and unsubscribe in <c>OnUnmount</c>. Components inside the routed page
    ///     subtree usually don't need this — the router re-renders them on navigation.
    /// </summary>
    public event EventHandler? Changed;

    // The pages of the route on screen, outermost first, as the router last bound them to the address.
    private readonly List<Component> _shown = [];

    /// <summary>The pages of the route on screen, outermost first.</summary>
    internal IReadOnlyList<Component> Shown => _shown;

    /// <summary>The router bound <paramref name="page" /> at its place in the route.</summary>
    internal void Shows(int index, Component page)
    {
        if (index < _shown.Count && ReferenceEquals(_shown[index], page))
        {
            return;
        }

        // Another page here: whatever stood below the one before it went with it.
        _shown.RemoveRange(Math.Min(index, _shown.Count), _shown.Count - Math.Min(index, _shown.Count));
        _shown.Add(page);
    }

    /// <summary>
    ///     The route table this session navigates within, or <c>null</c> for every page in every assembly.
    /// </summary>
    /// <remarks>
    ///     Set by a host that serves more than one application, to the application the session was opened for,
    ///     so a live navigation and the session's <see cref="Router" /> resolve against the same table its
    ///     first request did (#1094). Without it a host-app session could render a mounted application's pages
    ///     inside its own document. A provider rather than a list, because the table changes under hot reload:
    ///     it is asked again on every resolution, which the registry's per-tree cache keeps cheap.
    /// </remarks>
    internal Func<IReadOnlyList<Route>>? Table { get; set; }

    /// <summary>
    ///     The page of the current route its signed-in person may not open, or <c>null</c> when they may open all of it.
    /// </summary>
    /// <remarks>
    ///     Set by the host from the route's guard, before the route renders. The router renders the layouts above that
    ///     page as usual and the forbidden sentence in its place, so the app's frame stays around the message. Setting a
    ///     new value raises <see cref="Changed" />.
    /// </remarks>
    internal Type? Forbidden
    {
        get => _forbidden;
        set
        {
            if (_forbidden == value)
            {
                return;
            }

            _forbidden = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // The address whose page found nothing of what it was asked for (a NotFound that reached the root
    // boundary as it loaded), or null. Kept with the query instance it was at, as the root boundary keeps where it faulted.
    private (string Path, IQueryCollection Query)? _missingAt;

    /// <summary>
    ///     Whether the page at this address found nothing of what it was asked for — <c>await Order.Find(id)</c> threw
    ///     <see cref="NotFound" /> as it loaded — so the router draws the app's not-found page in its place.
    /// </summary>
    /// <remarks>Any other address is another page: moving away ends it, and nothing raises <see cref="Changed" />.</remarks>
    internal bool IsMissing =>
        _missingAt is { } at && string.Equals(at.Path, _path, StringComparison.Ordinal) && ReferenceEquals(at.Query, _query);

    /// <summary>Says that the page at this address found nothing (<see cref="IsMissing" />).</summary>
    internal void MarkMissing() => _missingAt = (_path, _query);

    // The address whose page says itself that what it names is not there: a form over a query that found no record.
    private string? _saidMissingAt;

    /// <summary>
    ///     Whether the page at this path stays and says itself that the record it names is not there, so the first
    ///     response answers 404 with that page.
    /// </summary>
    internal bool SaysMissing => string.Equals(_saidMissingAt, _path, StringComparison.Ordinal);

    /// <summary>Says that the page at this address tells the reader its record is not there (<see cref="SaysMissing" />).</summary>
    internal void MarkSaidMissing() => _saidMissingAt = _path;

    /// <summary>
    ///     The page being shown, in <paramref name="language" /> — the link a language switcher writes:
    ///     <c>Ui.Link.Href(route.In("de"))["Deutsch"]</c>, in an app that puts languages in its URLs
    ///     (<c>UseCulture(c =&gt; c.UrlPrefix = true)</c>).
    /// </summary>
    /// <remarks>
    ///     The same path and query, with the language prefix swapped: on <c>/en/about?tab=2</c>,
    ///     <c>route.In("de")</c> is <c>/de/about?tab=2</c> and <c>route.In("hu")</c>, for a default of
    ///     <c>hu</c>, is <c>/about?tab=2</c>. A component that writes one renders again when the page changes.
    ///     Another page in another language is <c>Routes.Contact().In("de")</c>.
    /// </remarks>
    /// <param name="language">A language the app ships, as a BCP&#160;47 tag: <c>"de"</c>.</param>
    public RouteUrl In(string language)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        LiveRenderContext.CurrentSync?.MarkCurrentReadsAmbientState();

        // Not a read: what a page has no use for, its link to another language may lack.
        return Here(_query) with { Language = language };
    }

    /// <summary>
    ///     The page being shown with <paramref name="key" /> set in its query, every other key kept — a filter, a sort, a
    ///     page: <c>Ui.Button.Href(route.With("tab", "archived"))["Archived"]</c>.
    /// </summary>
    /// <remarks>
    ///     A <c>null</c> value takes the key out. A component that writes one renders again when the address moves, so the
    ///     link always carries the filters the reader set. Another page's is <c>Routes.DriversPage().With("tab", "archived")</c>.
    /// </remarks>
    /// <param name="key">The query parameter, matched without regard to case.</param>
    /// <param name="value">Its value; <c>null</c> removes it.</param>
    /// <returns>An in-app link to this page, in the language of the page it is used on.</returns>
    public RouteUrl With(string key, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        LiveRenderContext.CurrentSync?.MarkCurrentReadsAmbientState();

        return With([new KeyValuePair<string, string?>(key, value)]);
    }

    /// <summary>
    ///     The page being shown with <paramref name="changes" /> written into its query — a pair with no value takes its
    ///     key out, every other key stays: where a pager's link or a sort leads.
    /// </summary>
    /// <param name="changes">The keys to write, matched without regard to case.</param>
    /// <returns>An in-app link to this page, in the language of the page it is used on.</returns>
    internal RouteUrl With(IEnumerable<KeyValuePair<string, string?>> changes)
    {
        var query = RouteUrl.Changed(Query, changes);
        return LiveRenderContext.CurrentSync is not null && Components.Context.Get<ListRoute>() is { } list ? At(list.PathIn(this), query) : Here(query);
    }

    // This page under the query given: its page type makes it an in-app link.
    private RouteUrl Here(IEnumerable<KeyValuePair<string, StringValues>> query) => Here(RouteUrl.Changed(query, []));

    private RouteUrl Here(string? query) => At(RoutePath, query);

    private RouteUrl At(string path, string? query)
    {
        var page = RouteResolver.TryResolve(CurrentTable, path, out var chain, out var notFound) && !notFound && chain.Count > 0
            ? chain[^1]
            : null;
        return new RouteUrl(path, query, page);
    }

    /// <summary>
    ///     The languages this session writes into its URLs, or <c>null</c> when it keeps them out. Set by the host
    ///     from <see cref="Globalization.RaskCultureOptions.UrlPrefix" />, before the first render.
    /// </summary>
    internal UrlLanguages? Languages { get; set; }

    /// <summary>The language <see cref="Path" /> is in, or <c>null</c> when the session keeps languages out of its URLs.</summary>
    internal string? Language => Split()?.Language;

    /// <summary>
    ///     <see cref="Path" /> without its language prefix: what the routes are matched against.
    /// </summary>
    internal string RoutePath => Split()?.RoutePath ?? _path;

    /// <summary>
    ///     <paramref name="path" />, an address of this session's, without its language prefix — what the routes are
    ///     matched against: a destination the route has not moved to yet.
    /// </summary>
    internal string RoutePathOf(string path)
    {
        if (Languages is not { } languages)
        {
            return path;
        }

        return ReferenceEquals(path, _path) ? RoutePath : languages.Split(path).RoutePath;
    }

    // The path's language and route, worked out once per path: the router asks every frame and every link on the
    // page asks again. One reference, so a reader on another thread sees a whole answer or the previous one.
    private PathSplit? _split;

    private PathSplit? Split()
    {
        if (Languages is not { } languages)
        {
            return null;
        }

        var path = _path;
        if (_split is { } known && ReferenceEquals(known.Path, path) && ReferenceEquals(known.Languages, languages))
        {
            return known;
        }

        var (language, routePath) = languages.Split(path);
        return _split = new PathSplit(path, languages, language, routePath);
    }

    private sealed record PathSplit(string Path, UrlLanguages Languages, string Language, string RoutePath);

    /// <summary>The title as the pages of each walk declare it; the router and the render root drive it.</summary>
    internal RouteTitle TitleSource => _title;

    /// <summary>The table to resolve against now: the session's application, or the whole registry.</summary>
    internal IReadOnlyList<Route> CurrentTable => Table?.Invoke() ?? RouteRegistry.BuildTree();
}
