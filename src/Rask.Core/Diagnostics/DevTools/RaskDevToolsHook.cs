namespace Rask.Core.Diagnostics.DevTools;

/// <summary>The one place the runtime looks for an attached probe.</summary>
/// <remarks>
///     The probe is the host's, not the process's: a Server host with the devtools on puts its own into the flow of each
///     request it serves (and so into the live session, the renders and the work that request starts), so two hosts in one
///     process — a test run, an in-process restart — never report into each other's feeds. The browser runs one host per
///     process, so the probe its boot installs is <see cref="ProcessProbe" />, everyone's.
/// </remarks>
internal static class RaskDevToolsHook
{
    private static readonly AsyncLocal<IRaskDevToolsProbe?> Flow = new();

    /// <summary>
    ///     The probe of the host whose work this flow is: set by <c>Rask.DevTools</c> around each request of a host whose
    ///     devtools switched on; null otherwise.
    /// </summary>
    internal static IRaskDevToolsProbe? Probe
    {
        get => Flow.Value ?? ProcessProbe;
        set => Flow.Value = value;
    }

    /// <summary>The browser host's probe, installed once as it boots: the only host in its process.</summary>
    internal static IRaskDevToolsProbe? ProcessProbe { get; set; }

    /// <summary>
    ///     The probe to call, or null. Reads the feature switch first, so a build without the devtools folds
    ///     this to null and every call site's branch disappears with it.
    /// </summary>
    internal static IRaskDevToolsProbe? Active => RaskDevToolsFeature.IsEnabled ? Probe : null;
}
