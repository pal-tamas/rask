using Rask.Core.Diagnostics;

namespace Rask.Core.Components;

/// <summary>
///     Keeps a fault in one part of the page: when something inside throws, <c>Fallback</c> stands in its place and the rest goes on.
///     Without one the reader gets an error page, and never the exception.
/// </summary>
/// <remarks>
///     <para>Put one where a page has seams: around a panel, a chart, a list that asks another service.</para>
///     <list type="table">
///         <listheader><term>What throws</term><description>The reader sees</description></listheader>
///         <item><term>a drawing, or a moment like <c>OnMount</c></term><description>the nearest <c>Fallback</c>, or an error page with "Try again"; on the first request the status is 500</description></item>
///         <item><term>a handler, where no boundary of yours is around it</term><description>a toast, and the page as it was</description></item>
///         <item><term>an endpoint</term><description>a problem document with 500 and nothing of the exception</description></item>
///     </list>
///     <para>
///         Each names a reference of eight characters, and the log has it beside the exception, under <c>Rask.Errors</c>: ask the reader for
///         it. In Development the page shows the exception itself. "Try again" begins the part anew, its loading too.
///     </para>
///     <code source="BoomHandlerDemo.cs">https://rask.sh/docs/guides/errors/</code>
///     <code source="BoomRenderDemo.cs">https://rask.sh/docs/guides/errors/</code>
///     <code source="BoomNestedDemo.cs">https://rask.sh/docs/guides/errors/</code>
///     <para><b>Saying no is no fault</b></para>
///     <para>
///         A <see href="https://rask.sh/docs/guides/refusals/">refusal</see> shows its own sentence instead, and a page whose record is
///         not there shows the not-found page, with 404.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>P[ex.Message]</c> in the fallback. An exception's text may hold a query, a path or a password. Say what the reader can do.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Rates : Component
/// {
///     private string _rate = "";
///
///     protected override async Task OnMount() => _rate = await Load();
///
///     protected override Component? Render() => P[_rate];
///
///     private static Task<string> Load() => throw new HttpRequestException("The bank does not answer.");
/// }
///
/// public sealed partial class Start : Component
/// {
///     protected override Component? Render() =>
///     [
///         H1["Good morning"],
///         ErrorBoundary.Fallback((_, retry) => Div[
///             P["Today's rates are not there."],
///             Button.OnClick(retry)["Try again"]
///         ])[Rates]
///     ];
/// }
///     ]]></code>
/// </example>
/// <page address="errors" title="When something fails" group="Frontend" order="13" steps="none" search="Error boundaries and error pages in C#" />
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
