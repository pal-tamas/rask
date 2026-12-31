using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Core.Components;

/// <summary>
///     An <c>a</c> that knows whether it points at the current page, and adds <c>ActiveClass</c> when it
///     does. Takes a type-safe <c>RouteUrl</c> rather than a string, so a renamed route breaks the build
///     instead of the link.
///     <see href="https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/a">MDN</see>
/// </summary>
[DrawnOnce]
public sealed partial class NavLink : Element
{
    // Re-renders itself when the route changes (StateHasChanged), unlike a plain tag.
    private protected override bool OwnsRenderHandle => true;

    // Cached at mount because LiveRenderContext.Current is null during disposal, so
    // Unmount can't re-resolve RouteState from the render scope.
    private RouteState? _route;
    protected override string TagName => "a";

    /// <summary>
    ///     Where the link goes, as a generated route URL — <c>Routes.Orders()</c> rather than
    ///     <c>"/orders"</c>.
    /// </summary>
    public RouteUrl? Href { get; set; }

    // The path the active state is compared against, when it differs from Href. Use it for a link that
    // should stay active across a whole section: Href the canonical landing route (e.g. /realtime/BTC)
    // and Match the section root (/realtime) with ActiveMatch: Prefix. Null falls back to Href.

    /// <summary>
    ///     The URL to compare against the current location, when that differs from <c>Href</c>. Defaults to
    ///     <c>Href</c>.
    /// </summary>
    public RouteUrl? Match { get; set; }

    // null defaults to "active" at use site so the generated factory exposes ActiveClass
    // as a normal optional parameter — properties with initializers are excluded by the
    // factory generator. To opt out of active styling, pass an empty string.

    /// <summary>The class added while the link is active. Defaults to <c>active</c>.</summary>
    public string? ActiveClass { get; set; }

    // Optional: null is treated as Exact (the default match mode).

    /// <summary>
    ///     How exactly the URL must match to count as active: the whole path, or any prefix of it.
    /// </summary>
    public NavLinkMatch? ActiveMatch { get; set; }

    protected override Task OnMount()
    {
        // Subscribe to RouteState.Changed so a NavLink rendered outside the Router
        // subtree (e.g. a top-level sidebar in App.cs) still re-evaluates its active
        // state when navigation happens.
        _route = LiveRenderContext.Current?.Services?.GetService<RouteState>();
        if (_route is null)
        {
            return Task.CompletedTask;
        }

        _route.Changed += StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        if (_route is null)
        {
            return Task.CompletedTask;
        }

        _route.Changed -= StateHasChanged;
        return Task.CompletedTask;
    }

    protected override string? ResolveClass()
    {
        // Null ActiveClass → default "active". Empty string → user opted out of active styling.
        var active = ActiveClass ?? "active";
        if (!IsActive() || string.IsNullOrEmpty(active))
        {
            return Class;
        }

        return string.IsNullOrEmpty(Class) ? active : $"{Class} {active}";
    }

    protected override void WriteAttributes(StringBuilder sb)
    {
        // The link to the page being shown says so to assistive tech, not only with a class: `aria-current="page"`
        // is what a screen reader announces as "current page", and a class is invisible to it. Written in the
        // aria-* slot of the documented attribute order by standing in for Aria for the walk, and only when the
        // active state is not opted out (an empty ActiveClass) and the call site has not set aria-current itself.
        var ownAria = Aria;
        var current = !string.Equals(ActiveClass, string.Empty, StringComparison.Ordinal)
                      && ownAria?.ContainsKey("current") != true
                      && IsActive();
        if (current)
        {
            var aria = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (ownAria is not null)
            {
                foreach (var (name, value) in ownAria)
                {
                    aria[name] = value;
                }
            }

            aria["current"] = "page";
            Aria = aria;
        }

        try
        {
            base.WriteAttributes(sb);
        }
        finally
        {
            if (current)
            {
                Aria = ownAria;
            }
        }

        if (Href is not null)
        {
            // Prefixed with the deploy's PathBase, exactly as scoped-asset URLs already are (#975).
            //
            // A generated Routes.* URL is the route's own path, so under a sub-path deploy the anchor
            // came out root-relative and missing the prefix: served at /docs/, the link said /guides/x.
            // Clicking it in the app worked, which is why this survived — the runtime intercepts the
            // click and routes client-side against its own PathBase. Everything that is NOT an
            // intercepted click did not: open in a new tab, middle-click, copy link address, a crawler,
            // any reload of that URL. All of them went to the origin root and 404'd, so "send someone a
            // link to this page" produced a dead one.
            //
            // Prefixed HERE rather than in RouteUrl.ToString(), which is deliberate: the same value is
            // compared against RouteState.Path, and that is prefix-less. Carrying the prefix inside the
            // type would fix the anchor and break every match.
            AppendUrlAttr(sb, "href", LiveOptions.PathBase + Href.Value);
        }

        AppendAttr(sb, "data-rask-nav", null);
        AppendSectionSpy(sb);
    }

    // A link to a section of a page (/#contact) is never active here: the fragment never reaches the server. It
    // hands its active class to the runtime instead, which marks it while that section is the one being read
    // (rask-hooks/nav-spy.ts). Not when the active state is opted out.
    private void AppendSectionSpy(StringBuilder sb)
    {
        var active = ActiveClass ?? "active";
        if (Href?.Path.Contains('#', StringComparison.Ordinal) == true && active.Length > 0)
        {
            AppendAttr(sb, "data-rask-nav-spy", active);
        }
    }

    // Match overrides Href for the active comparison (link one place, light up for a section).
    private bool IsActive() => (Match ?? Href) is { } target && Shows(target, ActiveMatch ?? NavLinkMatch.Exact);

    /// <summary>Whether the page on screen is the one <paramref name="target" /> leads to, or, by prefix, one beneath it.</summary>
    internal static bool Shows(RouteUrl target, NavLinkMatch match)
    {
        var route = LiveRenderContext.Current?.Services?.GetService<RouteState>();
        if (route is null)
        {
            return false;
        }

        return match switch
        {
            // The address, which carries the language prefix RouteState.Path does when the app puts languages in its URLs.
            NavLinkMatch.Exact => MatchExact(route, target.AddressIn(route), target.QueryString),
            NavLinkMatch.Prefix => MatchPrefix(route.Path, target.AddressIn(route)),
            _ => false
        };
    }

    private static bool MatchExact(RouteState route, string hrefPath, string? hrefQuery)
    {
        if (!PathsEqual(route.Path, hrefPath))
        {
            return false;
        }

        if (string.IsNullOrEmpty(hrefQuery))
        {
            return true;
        }

        foreach (var pair in ParseQuery(hrefQuery))
        {
            if (!route.Query.TryGetValue(pair.Key, out var values))
            {
                return false;
            }

            if (!values.Contains(pair.Value, StringComparer.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchPrefix(string currentPath, string hrefPath)
    {
        var cur = TrimSlash(currentPath);
        var pre = TrimSlash(hrefPath);
        if (pre.Length == 0)
        {
            return true;
        }

        if (cur.Equals(pre, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return cur.Length > pre.Length
               && cur.StartsWith(pre, StringComparison.OrdinalIgnoreCase)
               && cur[pre.Length] == '/';
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(TrimSlash(a), TrimSlash(b), StringComparison.OrdinalIgnoreCase);

    private static string TrimSlash(string s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        return s.Length > 1 && s[^1] == '/' ? s[..^1] : s;
    }

    private static IEnumerable<KeyValuePair<string, string>> ParseQuery(string qs)
    {
        var s = qs.StartsWith('?') ? qs[1..] : qs;
        if (s.Length == 0)
        {
            yield break;
        }

        foreach (var part in s.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
            {
                yield return new KeyValuePair<string, string>(Uri.UnescapeDataString(part), string.Empty);
            }
            else
            {
                yield return new KeyValuePair<string, string>(
                    Uri.UnescapeDataString(part[..eq]),
                    Uri.UnescapeDataString(part[(eq + 1)..]));
            }
        }
    }
}
