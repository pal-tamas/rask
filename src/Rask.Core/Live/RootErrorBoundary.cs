using Rask.Core.Components;

namespace Rask.Core.Live;

// The document root installed by Rask.Server.MapRask<TApp> and Rask.Wasm.WasmHostBuilder. Two jobs:
//
//  1. It COMPOSES THE PAGE SHELL around the App. The App renders straight into <body>; the doctype,
//     <html>, <head> and <body> are the framework's, built here from the App's own Shell/HtmlLang/
//     BodyClass hooks. Nothing about the shell depends on the App remembering to render it, which is
//     what let the old contract fail at runtime (a missing <body> left the runtime <script> nowhere to
//     land) and is why the shell-token scan and RASK021's runtime backstop are gone.
//  2. It is the root ERROR BOUNDARY: a render-time, async-lifecycle or event-handler exception
//     anywhere in the App's subtree produces a styled fallback instead of an HTTP 500 / blank screen.
//     The boundary sits INSIDE <body>, so a fault now replaces the app's content and keeps the
//     document — the head assets, the <html> attributes and the body class all survive it.
//
// The user's App becomes a framework-tracked child of this wrapper via GetOrCreate, which
// is what lets RenderAsLiveRoot's CollectAlive pass still walk through it for disposal and
// post-render lifecycle (OnRendered, etc.).
internal sealed class RootErrorBoundary : Component
{
    public RootErrorBoundary(Component inner) => Inner = inner;

    // Exposed so the host can forward the IRenderHandle assignment to the inner App after
    // wrapping. Without this, App.StateHasChanged() would no-op (its handle is null) until
    // the first GetOrCreate inside Render() lazily forwards the handle.
    internal Component Inner { get; }

    /// <summary>
    ///     Whether the most recent render walk ended up showing the fallback rather than the app.
    /// </summary>
    /// <remarks>
    ///     The boundary catches the exception, so nothing escapes <c>RenderAsLiveRoot</c> and the caller
    ///     cannot otherwise tell a crashed page from a healthy one — which is why the initial GET for a
    ///     page that threw used to answer <c>200 OK</c> (#607). Set from inside the fallback delegate,
    ///     which runs exactly when the fallback is rendered, and cleared at the top of each
    ///     <see cref="Render" /> — the delegate is invoked by the serializer walking the tree this method
    ///     returns, so the clear always precedes the set.
    /// </remarks>
    internal bool RenderedFallback { get; private set; }

    /// <summary>
    ///     The exception that tripped the fallback, or <c>null</c> when the app rendered.
    /// </summary>
    /// <remarks>
    ///     <see cref="RenderedFallback" /> is enough to REFUSE a faulted render — which is what the
    ///     hosts and the prerender pass do — but not enough to fix it. A build-time pass in particular
    ///     has no browser console and no request log to fall back on: without this, a page it declined
    ///     to write is a URL that ships as an empty boot shell to crawlers for a reason nobody can
    ///     name. Held alongside the flag and cleared with it.
    /// </remarks>
    internal Exception? FallbackError { get; private set; }

    /// <summary>
    ///     What the host writes into every document around the App — see <see cref="RaskDocumentDefaults" />.
    ///     Set by the host on the App's own root only, so a mounted app keeps its own document.
    /// </summary>
    internal RaskDocumentDefaults? Defaults { get; init; }

    protected override bool BypassRenderCache => true;

    // The root is walked first, so its contribution leads the head — ahead of the App's own title and links,
    // and deduplicated against them, so an App that still writes one of these emits it once.
    protected override Component? HeadAssets => Defaults is { } defaults ? DefaultHead(defaults) : null;

    private static Component DefaultHead(RaskDocumentDefaults defaults)
    {
        var pathBase = LiveOptions.PathBase;
        List<Component> head =
        [
            Meta.Charset("utf-8"),
            Meta.Name("viewport").Content("width=device-width, initial-scale=1"),
            // Before the stylesheets: it is the only code that runs ahead of the first paint, so the only place a dark
            // page can start dark. An App that writes its own keeps its own, here (HeadAssetRegistry, by its marker).
            AppearanceScript,
        ];

        if (defaults.KitStylesheet is { } kit)
        {
            head.Add(Link.Rel("stylesheet").Href(kit(pathBase)));
        }

        if (defaults.AppStylesheet is { } stylesheet)
        {
            // Named by its hash where the host serves it, so the browser keeps it until it changes.
            // The same link an app's own AppStylesheet writes, so a page that writes both gets it once.
            head.Add(global::Rask.Core.Components.AppStylesheet.Of(stylesheet, defaults.AppStylesheetVersion?.Invoke()));
        }

        return [.. head];
    }

    private static LiveRenderContext? Current => LiveRenderContext.Current;

    protected override Component? Render()
    {
        // An internal type in the message helps nobody: if this fires, the reader wrote none of the
        // words in it. Say what they did instead — rendered a component outside a live render.
        var ctx = Current
                  ?? throw new InvalidOperationException(
                      "A Rask app was rendered outside a live render context, so the framework's root "
                      + "error boundary has nothing to wrap. Render through the host — MapRask<TApp>() "
                      + "on the server, the WASM host builder in the browser — or, in a test, through "
                      + "Rendered.Render, which sets one up for you.");
        var inner = ctx.GetOrCreate(Inner.GetType(), _ => Inner);

        // Propagate the "force the root to re-execute this frame" contract that
        // RenderAsLiveRootCore applies to its own root. Without this the inner App would
        // serve its cached render whenever no descendant marked itself dirty, missing
        // changes to externally-observed state (e.g. IUserProvider.Current after a WS
        // reconnect's Set(user); RouteState mutations are already covered by Router's
        // own BypassRenderCache).
        inner.MarkDirtyForFrame();

        // App used to be the live root, where RenderAsLiveRootCore fires lifecycle directly
        // via RaiseLifecycleBeforeRender(false). Now that the wrapper is the root, the App
        // is a child — NotifyParameters here replicates the same call so Mount /
        // Updated still fire on the App exactly as they used to.
        LiveRenderContext.NotifyParameters(inner, false);

        // The second parameter is the boundary's Recover, and it used to be discarded. Forwarding it
        // gives the page a "Try again" that clears the error and re-renders in place — worth having
        // because the common fault is a handler that threw rather than a render that cannot succeed, so
        // the tree is intact and recovering keeps the session, the state and the scroll position that a
        // reload throws away.
        // The boundary is resolved explicitly rather than through the generated factory because the
        // fallback needs to ask it HOW it was tripped (see below), and the factory's delegate only
        // receives the exception and Recover. Same positional identity either way: GetOrCreate keys on
        // (type, position), and this is the only ErrorBoundary this method resolves — the shell
        // elements below are counted per type, so adding them cannot move it.
        var boundary = (ErrorBoundary)ctx.GetOrCreate(typeof(ErrorBoundary), static _ => new ErrorBoundary { IsRoot = true });

        RenderedFallback = false;
        FallbackError = null;
        RecoverOnceTheReaderHasGoneElsewhere(ctx, boundary);
        boundary.SetProps(
            Defaults is { Toasts: not null } defaults ? WithBuiltIns(ctx, inner, defaults) : [inner],
            (ex, recover) => Fallback(ctx, boundary, inner, ex, recover));

        var document = ComposeDocument(inner, boundary);

        // A collection expression, not F.Fragment(): the factory would make the wrapper a tracked child
        // and retain it, and this one is pure grouping — two children that never change, on the one
        // component that re-renders every frame. Retained per live session it measures; allocated per
        // render it does not (it is the same transient Fragment every root render used to build for the
        // App's own [Doctype(), Html(...)]).
        return [CoreDoctype, document];
    }

    // What the host draws after the app: the kit's question dialogs, closed until the runtime asks something in them, and the toasts.
    private static Component[] WithBuiltIns(LiveRenderContext ctx, Component inner, RaskDocumentDefaults defaults) =>
        defaults.DrawsQuestions && KitParts.Questions is { } questions
            ? [inner, ctx.GetOrCreate(questions.Type, questions.Create), BuiltInToasts(ctx, defaults)]
            : [inner, BuiltInToasts(ctx, defaults)];

    // `Toast.Success("Saved")` shows with nothing mounted: the host gave a look, and this outlet — after the app, so it
    // stacks above it — draws with it unless the app mounted its own.
    // A static factory and the template set afterwards: the root renders every frame, and a factory closing over the
    // template would be a delegate allocated per frame for an outlet created once per session.
    private static ToastOutlet BuiltInToasts(LiveRenderContext ctx, RaskDocumentDefaults defaults)
    {
        var outlet = (ToastOutlet)ctx.GetOrCreate(
            typeof(ToastOutlet), static _ => new ToastOutlet { Template = NoToasts, BuiltIn = true, KeepsAcrossNavigation = false });
        outlet.Template = defaults.Toasts!;
        outlet.AutoDismissAfter = defaults.ToastDuration;
        outlet.TemplateTimes = defaults.ToastsTimeThemselves;
        outlet.TemplateKeepsItsPlace = defaults.ToastsKeepTheirPlace;
        return outlet;
    }

    private static readonly Func<IReadOnlyList<Messaging.ToastMessage>, Action<int>, Component> NoToasts =
        static (_, _) => throw new InvalidOperationException("The built-in toast outlet renders with the host's template, set before its first render.");

    private Component Fallback(
        LiveRenderContext ctx, ErrorBoundary boundary, Component inner, Exception ex, Action recover)
    {
        // In development, a fault the tree survived is shown OVER the app instead of replacing it.
        //
        // The full-document swap is right in production and wrong in development, where a handler
        // that throws is the common case rather than the exceptional one: it takes the scroll
        // position, the form input, the expanded panels and the route with it, so the developer
        // loses the state that produced the bug at the moment they most want to look at it.
        //
        // Only for a HANDLER's fault, which the tree survived. After a render fault, re-rendering the
        // subtree that just threw would only throw again, and a lifecycle hook that faulted left its
        // component without what it was loading, on its placeholder for good — so both replace the page,
        // in development as in production, which is the honest outcome.
        if (boundary is { Source: ErrorSource.Action } && DevErrorInfo.From(ex, "handler") is { } devError)
        {
            ctx.ReportDevError(devError);

            // Clear without asking for a render: this render is already in flight and is about to
            // show the app. Recover() would signal one, and the signal would land while the walk
            // that set it is still running.
            boundary.ClearErrorInRender();
            return inner;
        }

        // A page that found nothing of what it was asked for — `await Order.Find(id)` as it loaded — is not a fault:
        // the app's not-found page stands in its place, in its layout, and the first response answers 404. Once per
        // address: the not-found page finding nothing too, or an app with no not-found page to route to, is the
        // error page below, which says the sentence.
        if (boundary is { Source: not ErrorSource.Action } && NotFoundOf(ex) is not null
            && ctx.Services?.GetService(typeof(Routing.RouteState)) is Routing.RouteState { IsMissing: false } route)
        {
            route.MarkMissing();
            boundary.ClearErrorInRender();
            return inner;
        }

        RenderedFallback = true;
        FallbackError = ex;
        _faultedAt ??= Address(ctx);

        // Body content only — the document around it is this component's, and it is already built
        // by the time the boundary trips. OwnsDocument lets the page contribute its own <title> and
        // the charset/viewport meta, so it is complete even when the App threw before contributing
        // any head of its own; a nested boundary's fallback replaces one widget and says nothing
        // about the document, which is why the flag exists rather than being unconditional.
        return new DefaultErrorPage(ex, recover) { OwnsDocument = true };
    }

    // The NotFound in what a load threw, looking through the wrappers a call adds.
    internal static NotFound? NotFoundOf(Exception thrown) => thrown switch
    {
        NotFound missing => missing,
        AggregateException { InnerExceptions: [var only] } => NotFoundOf(only),
        System.Reflection.TargetInvocationException { InnerException: { } inner } => NotFoundOf(inner),
        _ => null,
    };

    // Where the reader was when the error page took the app's place, or null while the app is shown.
    private (string Path, object Query)? _faultedAt;

    // The error page stands in for the page that faulted, not for the app: Back, or any address but that one,
    // is another page, and it is drawn. One that faults too trips the boundary again.
    private void RecoverOnceTheReaderHasGoneElsewhere(LiveRenderContext ctx, ErrorBoundary boundary)
    {
        if (_faultedAt is not { } faultedAt)
        {
            return;
        }

        if (boundary.Error is null)
        {
            _faultedAt = null;
        }
        else if (Address(ctx) is { } now && !(string.Equals(now.Path, faultedAt.Path, StringComparison.Ordinal) && ReferenceEquals(now.Query, faultedAt.Query)))
        {
            _faultedAt = null;
            boundary.ClearErrorInRender();
        }
    }

    private static (string Path, object Query)? Address(LiveRenderContext ctx) =>
        ctx.Services?.GetService(typeof(Routing.RouteState)) is Routing.RouteState route ? (route.Path, route.QueryForRouting) : null;

    // Compose the document. The App's Shell override is user code that builds components, so it is
    // held to the same promise as its Render(): a throw shows the error page rather than escaping to
    // the host as a 500. The framework's own default shell takes over for that render — a custom
    // shell cannot be trusted after it has just failed, and the error page needs a document to live
    // in.
    private Component ComposeDocument(Component inner, ErrorBoundary boundary)
    {
        var head = Head;
        try
        {
            // A shell that forgot its Body element gets one, or the page paints and never connects (#1234).
            return ShellBodyRepair.Ensure(inner.ShellInternal(head, boundary), head, boundary, inner.GetType());
        }
        catch (Exception ex)
        {
            boundary.TripInRender(ex);
            return ShellInternal(head, boundary);
        }
    }
}
