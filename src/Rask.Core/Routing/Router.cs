using Rask.Core.Components;
using Rask.Core.Live;

namespace Rask.Core.Routing;

/// <summary>
///     Matches the current URL against the app's routes and renders the page that wins. Place one near the
///     root of the app; the pages themselves are registered by their <see cref="RouteAttribute" />, so
///     there is no table to maintain.
/// </summary>
[DrawnOnce]
public sealed class Router : Component
{
    private readonly RouteState _state;
    private readonly RoutePageInstances _pages;
    private IReadOnlyList<RouteLeaf> _leaves = Array.Empty<RouteLeaf>();
    private IReadOnlyList<Route>? _routes;

    // The memoised match (#688). Render() runs on EVERY frame now — it has to, because it publishes
    // ctx.Route for the whole subtree (see BypassRenderCache below) — and RouteMatcher.TryMatch allocates
    // the chain list and the values dictionary each time it is asked. It is a pure function of the
    // flattened leaves and the path, and neither changes between renders except on navigation or a
    // `Routes` reassignment, so the answer is worth keeping. Same spirit as the `Routes` setter's
    // reference cache just below, which already refuses to re-flatten the same tree.
    //
    // The results are safe to share across frames because nothing mutates them: RouteChainRenderer reads
    // Chain by index and hands Values to PageBinder, which also only reads. The per-frame part of the
    // state is RouteRenderState — its Cursor, and the Query, both of which are still taken fresh below.
    private IReadOnlyList<RouteLeaf>? _matchedLeaves;
    private string? _matchedPath;
    private IReadOnlyList<Type>? _matchedChain;
    private IReadOnlyDictionary<string, string?>? _matchedValues;
    private bool _matched;

    // Whether this router is the one the page's title is read from — see RouteRenderState.NamesThePage.
    private bool _namesThePage;

    public Router(RouteState state)
    {
        _state = state;
        _pages = new RoutePageInstances(this);
        // From the first page on: where each was left is asked for later (RouteUrl.AsLeft).
        _ = ListAddresses.Of(state);
    }

    // Settable from the auto-generated factory. A null assignment resolves to the session's route
    // table (RouteState.CurrentTable) so `Router()` (the zero-arg call shape) Just Works — the
    // generated factory passes Routes: null on every render and the setter fills in the default,
    // which is also what lets a hot-reloaded table reach it. The reference cache below prevents
    // pointless re-flattening on same-tree re-renders.
    /// <summary>
    ///     The route table to match against. Leave it unset — the default — and the router uses every
    ///     <c>[Route]</c>-attributed page of the application this session belongs to: every loaded assembly's
    ///     pages, except those of an application mounted under its own prefix on the same host. That is what
    ///     an ordinary app wants. Supply a list only to route over a set you build yourself.
    /// </summary>
    public IReadOnlyList<Route>? Routes
    {
        get => _routes;
        set
        {
            var resolved = value ?? _state.CurrentTable;
            if (ReferenceEquals(_routes, resolved))
            {
                return;
            }

            _routes = resolved;
            _leaves = RouteFlattener.Flatten(resolved);
        }
    }

    // Render() publishes ctx.Route — per-FRAME state that the whole subtree below reads and that
    // exists only for as long as this frame's walk. The render cache breaks that: a Router whose
    // props and state are both clean is skipped, ctx.Route is never assigned, and any descendant
    // that does render (a fresh Outlet, say) reaches RouteChainRenderer with a null route and
    // throws "requires an active route context" — the whole page becomes an error boundary.
    //
    // The same reasoning covers Outlet, which advances RouteRenderState.Cursor: the cursor is
    // frame-global and positional, so the chain is only coherent if EVERY participant in the walk
    // runs on EVERY frame. Half a cached chain hands a page the wrong chain index.
    //
    // This is cheap to pay: Render() here is a route match plus a chain entry, and the page
    // components the chain resolves to are still cached normally — the expensive half is untouched.
    //
    // Not new to the chain surface, but only reachable there: the generated factory used to
    // re-apply every property each render, so nothing was ever actually render-cached and this
    // could not fire. See #682.
    protected override bool BypassRenderCache => true;

    // Subscribe to RouteState.Changed so Render() re-executes on every nav and the
    // route chain reflects the new path/query. Unsubscribe in Unmount.
    protected override Task OnMount()
    {
        _state.Changed += StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        _state.Changed -= StateHasChanged;
        if (_namesThePage)
        {
            _state.TitleSource.Publish(null);
        }

        return Task.CompletedTask;
    }

    protected override Component? Render()
    {
        // Without its language prefix, when the app puts languages in its URLs: /en/about is /about's page.
        var path = _state.RoutePath;
        if (!ReferenceEquals(_matchedLeaves, _leaves)
            || !string.Equals(_matchedPath, path, StringComparison.Ordinal))
        {
            _matched = RouteMatcher.TryMatch(_leaves, path, out var matchedChain, out var matchedValues);
            _matchedLeaves = _leaves;
            _matchedPath = path;
            _matchedChain = matchedChain;
            _matchedValues = matchedValues;
        }

        // The first router of a walk names the page; one rendered inside a page of another does not. A path
        // nothing matches has no title, and saying so is what replaces the title of the page before it.
        var ctx = LiveRenderContext.Current;
        var outer = ctx?.Route;
        _namesThePage = ctx is not null && outer is null;
        if (_namesThePage)
        {
            _state.TitleSource.BeginWalk();
        }

        var chain = _matchedChain;
        var values = _matchedValues;

        // The page here found nothing of what it was asked for (`await Order.Find(id)` threw NotFound): the
        // app's not-found page stands in its place, in its layout, as at an address no page answers.
        if (outer is null && _state.IsMissing && NotFoundLeaf(path) is ({ } missingChain, { } missingValues))
        {
            chain = missingChain;
            values = missingValues;
        }
        else if (!_matched)
        {
            if (_namesThePage)
            {
                ctx!.Route = RouteRenderState.Unmatched(path, _state.TitleSource);
            }

            return new Fragment();
        }

        if (ctx is null)
        {
            throw new InvalidOperationException(
                "Router must render under a Rask live root — start the app with RaskApp.Create(args).Run<App>(), or MapRask<TApp>() on a hand-wired host.");
        }

        // A fresh RouteRenderState per frame even on a memoised match: its Cursor is per-frame walk
        // state, and the Query is read now rather than when the path last changed — `?page=2` moves
        // without the path moving.
        ctx.Route = new RouteRenderState(path, chain!, values!, _state.QueryForRouting)
        {
            Title = _namesThePage ? _state.TitleSource : null,
            Pages = _pages,
            Outer = outer,
            Forbidden = _state.Forbidden,
        };
        return RouteChainRenderer.RenderChainEntry(ctx);
    }

    // The not-found page's chain at this path — the leaf registered under the reserved catch-all — or nulls when the
    // table has none (the app serves every path with a catch-all of its own).
    private (IReadOnlyList<Type>? Chain, IReadOnlyDictionary<string, string?>? Values) NotFoundLeaf(string path)
    {
        foreach (var leaf in _leaves)
        {
            if (RouteRegistry.IsFallbackTemplate(leaf.FullTemplate) && leaf.Pattern.TryMatch(path, out var values))
            {
                return (leaf.Chain, values);
            }
        }

        return (null, null);
    }
}
