using Rask.Core.Routing;

namespace Rask.Core.Live;


/// <summary>
///     Renders an app to a complete HTML document with no host and no browser.
/// </summary>
/// <remarks>
///     <para>
///         For an app that has no server to render it per request — a browser-WebAssembly app published
///         to a static host. Without this, the first thing every visitor and every crawler receives is
///         the boot shell: a spinner, and the word "Loading". The app's real markup does not exist until
///         several megabytes of runtime have downloaded and started.
///     </para>
///     <para>
///         What comes back is what a browser would have been sent, wrapped in the same root boundary the
///         hosts install, and driven through the same waves a server's first response uses — so a page
///         whose <c>OnMount</c> loads build-time data writes the data rather than its placeholder.
///     </para>
///     <para>
///         <b>Check <see cref="PrerenderResult.Faulted" /> and
///         <see cref="PrerenderResult.TimedOut" /> before writing anything to disk.</b> A faulted render
///         still returns perfectly ordinary HTML — that is what a root boundary is for — so a caller that
///         writes it blindly publishes an error page under the route's own name, and nothing at build
///         time would say so.
///     </para>
/// </remarks>
public static class RaskPrerender
{
    // Set by the publish of a browser app, for the desktop build of the app that draws its pages (Rask.Wasm.Prerender.targets).
    internal const string BrowserAppVariable = "RASK_PRERENDER_OUT";

    /// <summary>Whether this process draws the pages of a browser app: its one visitor is the page, as in the browser.</summary>
    internal static bool DrawsBrowserApp => Environment.GetEnvironmentVariable(BrowserAppVariable) is { Length: > 0 };

    /// <summary>
    ///     Renders <paramref name="app" /> as a whole document, waiting for its async work to settle.
    /// </summary>
    /// <remarks>
    ///     Nothing is painted, so <c>OnFirstRender</c> and <c>OnRendered</c> do not run: what a page loads for its own HTML it loads in
    ///     <c>OnMount</c>, or with a <c>Query</c>.
    /// </remarks>
    /// <param name="app">The root component the host would mount.</param>
    /// <param name="services">
    ///     The app's services. Seed the route on this provider's <c>RouteState</c> before calling — which
    ///     page this renders is the caller's decision, because the caller is what holds the route table.
    /// </param>
    /// <param name="budget">
    ///     How long the waves may take in total. Prerendering can afford more than a request can: it
    ///     happens once, at build time, and nobody is waiting on a socket.
    /// </param>
    /// <param name="maxWaves">Wave cap. Defaults to <see cref="QuiescentRender.DefaultMaxWaves" />.</param>
    /// <param name="cancellationToken">
    ///     Abandons the render; see <see cref="QuiescentRender.Run" />. Nothing is returned for a
    ///     cancelled render, because there is nothing about it a caller should write down.
    /// </param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken" /> was cancelled.</exception>
    public static async Task<PrerenderResult> RenderDocument(
        Component app,
        IServiceProvider services,
        TimeSpan budget,
        int maxWaves = QuiescentRender.DefaultMaxWaves,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(services);

        // The same wrapper Rask.Server and Rask.Wasm install: it composes the shell from the app's
        // Shell / HtmlLang / BodyClass and catches anything the subtree throws. Going through it rather
        // than reimplementing the composition is the point — this has to be what a browser gets.
        var root = new RootErrorBoundary(app) { Defaults = (RaskDocumentDefaults?)services.GetService(typeof(RaskDocumentDefaults)) };

        Diagnostics.ErrorReference.RenderingForNobody();

        // No session renders this page, so nothing hands the walk a culture: it is the app's, carried for the
        // whole render — every wave, and the work they await.
        using var culture = Globalization.RaskCultureScope.PushFrom(services);

        // The page's element-ref ids count up from a seed of its address instead of being random, so two
        // publishes of one commit write the same bytes. Nothing when the caller opened the sequence already,
        // around the app's construction (WasmPrerender); the browser's first frame replaces them.
        using var ids = ElementRefIds.Prerender(
            (services.GetService(typeof(RouteState)) as RouteState)?.Path ?? string.Empty);
        var render = await QuiescentRender.Run(
            publishOnly => root.RenderUnpainted(services, publishOnly),
            budget,
            maxWaves: maxWaves,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return new PrerenderResult(
            render.Html, render.TimedOut, root.RenderedFallback, render.Waves, root.FallbackError)
        {
            WhyLive = StillPage.WhyLive(render.Html, root.AliveInternal(), render.Waves)
                      ?? (services.GetService(typeof(RouteState)) is RouteState { IsQueryRead: true } ? "it reads the address's query" : null),
        };
    }
    /// <summary>
    ///     Reads the registered route table and splits it into what a prerender pass can and cannot do.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Call after the app's routes are registered — the generator's <c>[Route]</c> registrations
    ///         run from module initializers, so simply touching the app assembly is enough.
    ///     </para>
    ///     <para>
    ///         "Can be prerendered" is decided on the parsed segments rather than by looking for a brace
    ///         in the template. The two agree today; only one of them keeps agreeing if the template
    ///         syntax ever grows a construct that contains no brace, or a literal that contains one.
    ///     </para>
    /// </remarks>
    public static PrerenderPlan PlanRoutes()
    {
        var paths = new List<string>();
        var skipped = new List<string>();

        foreach (var leaf in RouteFlattener.Flatten(RouteRegistry.BuildTree()))
        {
            // A route with no segments at all is the root, and it is prerenderable.
            if (leaf.Pattern.Segments.All(segment => segment.Kind == SegmentKind.Literal))
            {
                paths.Add(leaf.FullTemplate);
            }
            else
            {
                skipped.Add(leaf.FullTemplate);
            }
        }

        return new PrerenderPlan(paths, skipped);
    }
}
