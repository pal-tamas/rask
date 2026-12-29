namespace Rask.Core.Live;

public interface IRenderHandle
{
    Task RequestRender();

    /// <summary>
    ///     Request a "publish" render — same render walk, but skips re-firing
    ///     <c>OnRendered</c> / <c>OnRendered</c> on components that have
    ///     already rendered at least once. The framework uses this from
    ///     <c>OnRendered</c>'s continuation so state mutated post-await
    ///     paints, without re-entering the very lifecycle hook that scheduled the
    ///     render (which would loop). First-time renders still fire their hooks so
    ///     newly-mounted components get their first <c>OnRendered(firstRender:true)</c>.
    ///     Hosts that don't need the distinction can let the default impl forward to
    ///     <see cref="RequestRender" />.
    /// </summary>
    Task RequestPublishRender() => RequestRender();

    /// <summary>Told which component asked for the render being requested, so a session that is asked without end can say who.</summary>
    /// <param name="by">The component.</param>
    /// <param name="saved">Whether it asks because a save changed what it reads.</param>
    internal void Asked(Component by, bool saved = false)
    {
    }

    /// <summary>Where the <c>OnRendered</c> hooks of the walk in progress go on after an await; null leaves them where they are.</summary>
    internal SynchronizationContext? RenderedHooks => null;

    /// <summary>Whose turn it is on the page; null for a handle that draws nothing beside its handlers.</summary>
    internal PageTurn? Turn => null;

    /// <summary>Whether the last <see cref="RenderInScopeAsync" /> drew nothing: the handler was in one long stretch, and never gave it a turn.</summary>
    internal bool RepaintOwed => false;

    /// <summary>
    ///     How many renders in a row, each asked for by a hook of the one before it, the page's last render was: zero for
    ///     one an event or the reader asked for (<see cref="RenderPace.Depth" />).
    /// </summary>
    internal int RendersInARow => 0;

    /// <summary>Told that the render being requested is asked for by <paramref name="hook" />, one of <paramref name="by" />'s.</summary>
    /// <param name="by">The component whose hook asks.</param>
    /// <param name="hook">Which render started it, and whether it has asked before.</param>
    internal void AskedAfter(Component by, IHookContext hook)
    {
    }

    internal Task RenderInScopeAsync() => Task.CompletedTask;

    /// <summary>
    ///     A handler dispatched in <paramref name="flow" /> has started: its repaints are made in that flow rather than
    ///     in the flow of the continuation that asks for them (<see cref="SpawnedWork.StartIn{TState}" />). A handle
    ///     that does not repaint mid-handler keeps nothing.
    /// </summary>
    /// <param name="flow">The flow the handler was dispatched in.</param>
    internal void HandlerStarted(ExecutionContext? flow)
    {
    }

    /// <summary>The handler <see cref="HandlerStarted" /> was told of with <paramref name="flow" /> has ended.</summary>
    /// <param name="flow">The flow it was dispatched in.</param>
    internal void HandlerEnded(ExecutionContext? flow)
    {
    }

    /// <summary>
    ///     How long a handler runs before what it has changed so far is shown. Within it nothing is repainted
    ///     between its awaits, so one that finishes in time is one frame: the last. Zero repaints at every await.
    /// </summary>
    internal TimeSpan HandlerRepaintBudget => TimeSpan.Zero;

    /// <summary>
    ///     Whether events the browser sent are waiting their turn behind the work running now: read from pages this
    ///     render is about to leave behind, so it keeps their handlers findable (Component.StaleEvents.cs). A handle
    ///     that runs each event as it comes has none waiting.
    /// </summary>
    internal bool EventsWaiting => false;

    /// <summary>Whether this session's host runs in Development; a handle with no host of its own asks the work in progress.</summary>
    internal bool IsDevelopment => HostMode.IsDevelopmentInScope;

    /// <summary>
    ///     Runs work that arrived from the browser outside an event (a scoped script's callback) in order with the
    ///     session's event handlers. The Server session queues it on its handler chain; a single-threaded host runs it.
    /// </summary>
    internal void RunInOrder(Func<Task> work) => _ = work();

    /// <summary>
    ///     Makes a navigation a lifecycle hook asked for when no dispatch was waiting for it, in turn with the
    ///     session's event handlers: <paramref name="navigate" /> moves the route, and the session renders the
    ///     destination behind its guard and replaces the address.
    /// </summary>
    /// <returns><c>false</c> when this handle has no session to do it in.</returns>
    internal bool TryNavigate(Action navigate) => false;

    /// <summary>
    ///     Records a development fault to paint <em>over</em> the app, reported by
    ///     <c>RootErrorBoundary</c> during the render walk that follows it.
    /// </summary>
    /// <remarks>
    ///     It goes to the handle rather than staying on the <see cref="LiveRenderContext" /> because the
    ///     context is disposed when the walk ends, and the frame is built afterwards — a session reading
    ///     it from the context would find nothing. The session holds it until it writes the payload.
    ///     <para>
    ///         Defaulted to a no-op so the interface stays non-breaking, and so the non-session
    ///         implementations (the unit-test render handle) simply don't have an overlay.
    ///     </para>
    /// </remarks>
    internal void ReportDevError(DevErrorInfo error)
    {
    }

    // The render engine, surfaced to components during render (via LiveRenderContext → Component.HostEngine).
    // Defaulted here so the interface stays non-breaking; concrete sessions override with their own fact.
    internal RenderEngine Engine => RenderEngine.Server;

    // The session's culture, read fresh by LiveRenderContext at the top of every render walk.
    //
    // Pulled rather than pushed, and that is the whole point: LifecycleSyncContext deliberately calls
    // ExecutionContext.SuppressFlow() so a continuation cannot inherit InHandlerScope, and since .NET
    // Core CultureInfo.CurrentCulture lives in an AsyncLocal riding that same ExecutionContext. Anything
    // that had to FLOW to the render thread — the ambient culture, or an AsyncLocal of our own — would
    // be lost exactly there. Asking the session per walk is immune, because nothing has to survive.
    internal System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.CurrentCulture;

    // As above, for the language UI text renders in.
    internal System.Globalization.CultureInfo UICulture => System.Globalization.CultureInfo.CurrentUICulture;

    // Whether the culture above came from a SESSION or is merely the thread's.
    //
    // Load-bearing for <html lang>: without it, a render outside any session (a unit test, a static
    // ToHtml) would report the machine's locale as the document language, turning lang="en" into
    // lang="en-US" on a US machine. The process-wide RaskCulture.IsEnabled flag cannot answer this —
    // it only says whether SOME host in this process configured cultures, which is not a fact about
    // the render in front of you.
    internal bool HasCulture => false;

    // The values this session's controls chose that wait for the next action (Forms/PendingBinds). A handle
    // that is not a session holds none, and a control under it writes as it is chosen.
    internal Forms.PendingBinds? PendingBinds => null;

    // What the browser last sent for this session's fields, written back beside them by the render that answers
    // it (Forms/HeardValues). A handle that is not a session hears nothing.
    internal Forms.HeardValues? HeardValues => null;
}
