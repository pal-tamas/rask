namespace Rask.Core.Diagnostics;

/// <summary>
///     The framework's dependency-free diagnostic seam. <c>Rask.Core</c> (and the WASM host) deliberately
///     take no dependency on <c>Microsoft.Extensions.Logging</c>, yet still need to surface faults that
///     would otherwise be swallowed — a lifecycle hook that threw with no ancestor
///     <see cref="Rask.Core.Components.ErrorBoundary" />, a component <c>Dispose</c> that faulted, a duplicate sibling key, a
///     JS-invoke fault. Those sites call <see cref="Report" /> / <see cref="ReportOnce" /> instead of
///     writing to <see cref="Console.Error" /> directly.
///     <para>
///         The default <see cref="Sink" /> reproduces the historical <c>Console.Error</c> behaviour, so an
///         unconfigured app is unchanged. A server host keeps a sink of its own (<see cref="UseForHost" />), so what its
///         work reports goes to its own <c>ILogger</c> pipeline and not another host's in the process; a test captures
///         what its own flow reports (<see cref="Capture" />) without touching anybody else's. Kept <c>internal</c> for now: the public, documented host-facing knob
///         is introduced by the server-side observability layer that consumes this seam.
///     </para>
/// </summary>
internal static class RaskDiagnostics
{
    // The process's own record; a capture a test installs (Rask.Testing's CapturingDiagnostics) brings one of its own
    // for the flow it runs on (BeginReportOnceScope), so tests in parallel neither silence nor repeat each other.
    private static readonly ReportedOnce Global = new();
    private static readonly AsyncLocal<ReportedOnce?> Scoped = new();

    // A test's own sink, for its flow alone (Capture), and how many are open: while none is, a report never reads the
    // flow.
    private static readonly AsyncLocal<Captures?> Captured = new();
    private static int _captures;

    // Whether any host keeps a sink of its own (UseForHost): until one does, a report never looks up the work's host.
    private static int _hostSinks;

    /// <summary>
    ///     Where framework diagnostics go. Defaults to a <see cref="Console.Error" /> writer (matching the
    ///     framework's prior <c>"…: {ex}"</c> stderr format). A host bridges this to structured logging; a
    ///     test captures its own flow's instead (<see cref="Capture" />). Set to <c>null</c> to silence
    ///     framework diagnostics entirely. Read into a local before invocation, so reassigning it
    ///     concurrently with a <see cref="Report" /> is safe.
    /// </summary>
    /// <remarks>
    ///     The process's: what a report goes to when neither the flow (<see cref="Capture" />) nor the host whose work
    ///     reports it (<see cref="UseForHost" />) has a sink of its own.
    /// </remarks>
    public static Action<RaskDiagnosticEvent>? Sink { get; set; } = WriteToStandardError;

    /// <summary>
    ///     Makes <paramref name="sink" /> where the diagnostics of the host whose services are <paramref name="services" />
    ///     go — reported in its work, so two hosts in one process each log their own. False when the host registered
    ///     no <see cref="HostDiagnostics" />.
    /// </summary>
    internal static bool UseForHost(IServiceProvider services, Action<RaskDiagnosticEvent> sink)
    {
        if (services.GetService(typeof(HostDiagnostics)) is not HostDiagnostics host)
        {
            return false;
        }

        host.Sink = sink;
        Volatile.Write(ref _hostSinks, 1);
        return true;
    }

    /// <summary>
    ///     Sends what the calling flow reports — the test that calls it, and what it awaits or starts — to
    ///     <paramref name="sink" /> until the returned scope is disposed — and to every capture the flow has open beside it,
    ///     each until its own scope is disposed, in any order. Test seam: <see cref="Sink" /> is every other test's too.
    /// </summary>
    internal static IDisposable Capture(Action<RaskDiagnosticEvent> sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        Captured.Value = Captures.With(Captured.Value, sink);
        Interlocked.Increment(ref _captures);
        return new CaptureScope(sink);
    }

    // The flow's own sink, else the reporting work's host's, else the process's.
    private static Action<RaskDiagnosticEvent>? Target()
    {
        if (Volatile.Read(ref _captures) != 0 && Captured.Value is { } captured)
        {
            return captured.Deliver;
        }

        if (Volatile.Read(ref _hostSinks) != 0
            && Ambient.Services?.GetService(typeof(HostDiagnostics)) is HostDiagnostics { Sink: { } host })
        {
            return host;
        }

        return Sink;
    }

    /// <summary>
    ///     Surface a framework diagnostic through the active <see cref="Sink" />. A no-op when the sink
    ///     is <c>null</c>.
    /// </summary>
    public static void Report(RaskLogLevel level, string category, string message, Exception? exception = null)
    {
        // Snapshot the settable sink so a concurrent reassignment can't null it out mid-call.
        var sink = Target();
        var diagnostic = new RaskDiagnosticEvent(level, category, message, exception);
        DevTools.RaskDevToolsHook.Active?.DiagnosticReported(diagnostic);
        sink?.Invoke(diagnostic);
    }

    /// <summary>
    ///     Surface a diagnostic at most once per distinct <paramref name="dedupKey" />, bounded to
    ///     the last <see cref="ReportedOnce.Cap" /> distinct keys. <paramref name="messageFactory" /> is invoked only
    ///     when the event is actually delivered, so a condition that recurs every render on an
    ///     already-broken path (e.g. a duplicate key reappearing on each reconcile) pays nothing to build
    ///     its message after the first report. The dedup key is recorded only once the event is delivered,
    ///     so a diagnostic raised while the sink is momentarily <c>null</c> is not permanently suppressed.
    ///     Callers should namespace <paramref name="dedupKey" /> (e.g. <c>"dupkey:" + key</c>) so unrelated
    ///     call sites can't collide in the shared dedup set.
    /// </summary>
    public static void ReportOnce(
        string dedupKey,
        RaskLogLevel level,
        string category,
        Func<string> messageFactory,
        Exception? exception = null)
    {
        // Nothing to deliver to, so don't burn the dedup key — a later, real sink should still see it.
        var sink = Target();
        if (sink is null)
        {
            return;
        }

        if (!(Scoped.Value ?? Global).Add(dedupKey))
        {
            return;
        }

        var diagnostic = new RaskDiagnosticEvent(level, category, messageFactory(), exception);
        DevTools.RaskDevToolsHook.Active?.DiagnosticReported(diagnostic);
        sink.Invoke(diagnostic);
    }

    private static void WriteToStandardError(RaskDiagnosticEvent e) =>
        Console.Error.WriteLine(FormatDefault(e));

    // The single-line stderr rendering used by the default sink. Extracted so it can be unit-tested
    // without redirecting the process-global Console.Error stream.
    //
    // Carries the level and the category, which the event has always had and this always dropped. A host
    // with a bridge installed never sees this — but a host WITHOUT one (WASM until now, and any app that
    // hasn't wired logging) got a bare sentence with no severity and no subsystem, so
    // "framework said something" and "framework reported an error in the diff codec" read identically.
    // Fixing it here fixes it for every unbridged host at once, which a per-host bridge cannot.
    internal static string FormatDefault(RaskDiagnosticEvent e)
    {
        var head = $"[Rask:{e.Category}] {Label(e.Level)}: {e.Message}";
        return e.Exception is null ? head : $"{head}: {e.Exception}";
    }

    private static string Label(RaskLogLevel level) => level switch
    {
        RaskLogLevel.Error => "error",
        RaskLogLevel.Warning => "warning",
        _ => "info"
    };

    // Test hook: clears the ReportOnce dedup set so a test can exercise the once-per-key behaviour
    // deterministically regardless of what earlier tests reported.
    internal static void ResetReportOnceForTests()
    {
        (Scoped.Value ?? Global).Clear();
    }

    /// <summary>
    ///     Gives the calling flow — and what it awaits or starts from here — a ReportOnce record of its own, empty, until
    ///     the returned scope is disposed. What a test provokes is then reported to it once, whatever another test
    ///     running beside it reported, and resetting it resets nobody else's.
    /// </summary>
    internal static ReportOnceScope BeginReportOnceScope()
    {
        var before = Scoped.Value;
        Scoped.Value = new ReportedOnce();
        return new ReportOnceScope(before);
    }

    // The captures a flow has open, in the order they opened: each hears every report, and each leaves alone, in
    // whatever order they are disposed.
    private sealed class Captures(Action<RaskDiagnosticEvent>[] sinks)
    {
        internal static Captures With(Captures? open, Action<RaskDiagnosticEvent> sink) =>
            new([.. open?._sinks ?? [], sink]);

        private readonly Action<RaskDiagnosticEvent>[] _sinks = sinks;

        internal static Captures? Without(Captures? open, Action<RaskDiagnosticEvent> sink) =>
            open?._sinks.Where(each => !ReferenceEquals(each, sink)).ToArray() is { Length: > 0 } left ? new(left) : null;

        internal void Deliver(RaskDiagnosticEvent e)
        {
            foreach (var sink in _sinks)
            {
                sink(e);
            }
        }
    }

    // Takes this capture out of the flow's, leaving the others open.
    private sealed class CaptureScope(Action<RaskDiagnosticEvent> sink) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Captured.Value = Captures.Without(Captured.Value, sink);
                Interlocked.Decrement(ref _captures);
            }
        }
    }

    /// <summary>Puts back the record the flow had before <see cref="BeginReportOnceScope" />.</summary>
    internal readonly struct ReportOnceScope(ReportedOnce? before) : IDisposable
    {
        public void Dispose() => Scoped.Value = before;
    }
}
