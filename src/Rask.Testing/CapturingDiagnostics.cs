using Rask.Core.Diagnostics;

namespace Rask.Testing;

/// <summary>
///     Captures the framework diagnostics raised while it is installed, so a test can assert that
///     something was reported — or that nothing was.
/// </summary>
/// <remarks>
///     <para>
///         Swallow-and-log is the framework's primary failure mode for the faults it must not let escape:
///         a navigate that threw, a JS dispatch that faulted, a malformed frame, a lifecycle hook with no
///         boundary above it. Those go to <c>RaskDiagnostics</c>, which is <c>internal</c>, so an app
///         author had no supported way to assert on any of them — the fault was reported to stderr and
///         the test saw nothing.
///     </para>
///     <para>
///         This is a public wrapper rather than a public <c>RaskDiagnostics</c>: <c>Rask.Testing</c> is on
///         <c>Rask.Core</c>'s <c>InternalsVisibleTo</c> list, so the capability needs no new public seam
///         on the framework — and a public seam is an irreversible commitment where this is not.
///     </para>
///     <para>
///         <b>A capture hears its own test.</b> It takes what the flow that installed it reports — the test, what it
///         awaits, and the work it starts from there: the app it renders, the requests and sessions of the host it
///         drives in memory. A test running beside it, with a capture of its own or none, is never heard, and never
///         loses what it reports to this one. Captures nested in one flow each hear it.
///     </para>
///     <code>
///     using var diagnostics = CapturingDiagnostics.Install();
///     await page.On("#save").Click();
///     Assert.Empty(diagnostics.Errors);
///     </code>
/// </remarks>
public sealed class CapturingDiagnostics : IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<CapturedDiagnostic> _captured = [];

    // The error-level ones, republished whole on each capture: errors are rare, reads are not, and a reader
    // gets a snapshot no later capture can change under it.
    private CapturedDiagnostic[] _errors = [];
    private IDisposable? _flow;

    // The flow's own ReportOnce record while this capture is installed: a once-only diagnostic the test provokes is
    // reported to it whatever a test beside it reported. Installing used to clear the PROCESS's record instead, so a
    // test running in parallel heard its once-only diagnostics again.
    private RaskDiagnostics.ReportOnceScope _reportOnce;

    private CapturingDiagnostics()
    {
    }

    /// <summary>Installs a capture of what this test's flow reports. Dispose to remove it.</summary>
    public static CapturingDiagnostics Install()
    {
        var capture = new CapturingDiagnostics();
        capture._flow = RaskDiagnostics.Capture(capture.Capture);
        capture._reportOnce = RaskDiagnostics.BeginReportOnceScope();
        return capture;
    }

    /// <summary>Everything captured so far, oldest first.</summary>
    public IReadOnlyList<CapturedDiagnostic> Captured
    {
        get
        {
            lock (_gate)
            {
                return _captured.ToArray();
            }
        }
    }

    /// <summary>Captured events at error level — the ones that mean something was swallowed.</summary>
    public IReadOnlyList<CapturedDiagnostic> Errors => Volatile.Read(ref _errors);

    /// <summary>Captured events from one subsystem, e.g. <c>"Rask.Lifecycle"</c> or <c>"Rask.JsInvoke"</c>.</summary>
    public IReadOnlyList<CapturedDiagnostic> OfCategory(string category) =>
        Captured.Where(e => string.Equals(e.Category, category, StringComparison.Ordinal)).ToArray();

    /// <summary>Removes this capture: what the flow reports from here on goes where it went before.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _flow, null) is not { } flow)
        {
            return;
        }

        _reportOnce.Dispose();
        flow.Dispose();
    }

    private void Capture(RaskDiagnosticEvent e)
    {
        lock (_gate)
        {
            var captured = new CapturedDiagnostic((DiagnosticLevel)e.Level, e.Category, e.Message, e.Exception);
            _captured.Add(captured);
            if (captured.Level == DiagnosticLevel.Error)
            {
                Volatile.Write(ref _errors, [.. _errors, captured]);
            }
        }
    }
}
