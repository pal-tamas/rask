using Rask.Core.Diagnostics;

namespace Rask.Core.Components;

/// <summary>
///     Catches an exception thrown while rendering its children and shows <c>Fallback</c> in their place,
///     so one broken component degrades a region instead of taking down the page.
/// </summary>
/// <remarks>
///     Put boundaries where the page has natural seams — around a widget, a panel, a route's content —
///     rather than one at the root, which turns any failure into a blank screen. The boundary stays in its
///     failed state until the retry callback handed to <c>Fallback</c> is invoked.
/// </remarks>
public sealed class ErrorBoundary : Component
{
    /// <summary>
    ///     What to render when a child throws, given the exception and a callback that clears the error and
    ///     retries. Call that second argument from a "Try again" control — without it the boundary stays in
    ///     its failed state for as long as it is mounted.
    ///     <para>
    ///         Show the user something they can act on, not the exception: a message and a way forward. The
    ///         exception text can name internal paths, query shapes and credentials, so never print
    ///         <c>ex.Message</c> or its type to a visitor. The boundary has already logged it at Error with a
    ///         reference, and with no fallback at all the built-in page shows only that reference in Production.
    ///         The one message written for the visitor is a refusal's <c>Sentence</c> (a <see cref="Conflict" />, say):
    ///         with no fallback, the built-in page shows it in place of the reference.
    ///     </para>
    /// </summary>
    public Fn<Exception, Action, Component>? Fallback { get; set; }

    internal Exception? Error { get; private set; }

    /// <summary>The boundary the host puts around the whole app, which the app did not write.</summary>
    /// <remarks>
    ///     A handler's fault that only this one would take is said in a toast and the page stays
    ///     (<c>HandlerFault</c>): a boundary the app wrote is a request to take that part over, and this is not.
    /// </remarks>
    internal bool IsRoot { get; init; }

    /// <summary>Where <see cref="Error" /> came from. Meaningless when <see cref="Error" /> is null.</summary>
    /// <remarks>
    ///     Hides the builder entry named after the <c>&lt;source&gt;</c> tag, which is what this member
    ///     means. No <c>new</c> is needed for it: RASKSUP001 suppresses that CS0108.
    /// </remarks>
    internal ErrorSource Source { get; private set; }

    // Boundary state (Error) lives outside the framework's prop/state diff, so the cached
    // render result would never reflect a Trip(). BypassRenderCache forces Render() to run
    // every frame — same opt-out Router/DefaultNotFoundPage use for context-derived state.
    protected override bool BypassRenderCache => true;

    // Sugar for tests that construct an ErrorBoundary directly and need to seed both
    // props in one call.
    internal void SetProps(
        IEnumerable<Component>? children,
        Func<Exception, Action, Component>? fallback)
    {
        Children = children;
        Fallback = fallback is null ? null : new Fn<Exception, Action, Component>(fallback);
    }

    internal void Trip(Exception ex, ErrorSource source = ErrorSource.Render)
    {
        Record(ex, source);
        StateHasChanged();
    }

    /// <summary>
    ///     Records the error <b>without</b> asking for a render — the mirror of
    ///     <see cref="ClearErrorInRender" />, for a caller that is already inside the render which will
    ///     display the fallback (<c>RootErrorBoundary</c>, when the App's <c>Shell</c> override throws).
    ///     <see cref="Trip" /> would signal a render from inside the render that is about to show the
    ///     error, and since the same override throws again the frame after, that is a loop.
    /// </summary>
    internal void TripInRender(Exception ex) => Record(ex, ErrorSource.Render);

    // Every exception a boundary takes is logged with its reference, whatever the fallback then shows of it — a
    // refusal at Information, with no reference, since it is no fault.
    private void Record(Exception ex, ErrorSource source)
    {
        Error = ex;
        Source = source;
        ErrorReference.Record(ex, source switch
        {
            ErrorSource.Action => "an error boundary from an event handler",
            ErrorSource.Lifecycle => "an error boundary from a lifecycle hook",
            _ => "an error boundary from a render",
        });
    }

    /// <summary>
    ///     Clears the error <b>without</b> asking for a render — for a caller already inside the render
    ///     that is about to display the app anyway (the development overlay). <see cref="Recover" /> is the
    ///     one to use from a handler.
    /// </summary>
    internal void ClearErrorInRender() => Error = null;

    internal void SetParentBoundary(ErrorBoundary? parent)
    {
        // Stamp on first push so an error in this boundary's *own* fallback subtree (or
        // an async fault on this boundary itself) bubbles to the outer boundary.
        if (Boundary is null)
        {
            Boundary = parent;
        }
    }

    public void Recover()
    {
        if (Error is null)
        {
            return;
        }

        Error = null;
        StateHasChanged();
    }

    protected override Component? Render()
    {
        if (Error is null)
        {
            return new Fragment(Children);
        }

        if (Fallback is { } fallback)
        {
            // Pass Recover as a captured Action so the fallback subtree can register it as
            // an event handler (e.g. `Button(OnClick: recover)`) without the user needing
            // to capture the boundary instance themselves.
            return new Fragment(fallback.Invoke(Error, Recover)!);
        }

        return new DefaultErrorPage(Error);
    }
}
