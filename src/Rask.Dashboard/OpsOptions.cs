using Microsoft.Extensions.Logging;

namespace Rask.Dashboard;

/// <summary>Options for the batteries dashboard.</summary>
/// <settings section="Rask:Ops" page="dashboard" says="the dashboard" />
public sealed class OpsOptions
{
    /// <summary>
    /// Which actions the dashboard offers. Defaults to <see cref="RaskDashboardActions.Safe"/> — the
    /// destructive tier is deliberately not on by default, even for an operator page behind a policy.
    /// </summary>
    public RaskDashboardActions Actions { get; set; } = RaskDashboardActions.Safe;

    /// <summary>
    /// How often an open panel re-reads its counts. Default 2s.
    /// <para>
    /// Every open tab is a reader competing with the processors for SQLite's single write lock, so this is
    /// a real cost, not a free knob. Panels also stop polling after <see cref="MaxPollDuration"/>.
    /// </para>
    /// </summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long a panel keeps polling before it parks and offers a Resume button. Default 5 minutes.
    /// A dashboard left open on a wall display would otherwise poll forever.
    /// </summary>
    public TimeSpan MaxPollDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How many rows a queue panel shows per page. Default 25.</summary>
    public int PageSize { get; set; } = 25;

    /// <summary>Whether to capture logs for the log panel. Default <c>true</c>.</summary>
    public bool CaptureLogs { get; set; } = true;

    /// <summary>
    /// How many log entries the in-memory ring buffer holds. Default 500. The buffer is bounded by count,
    /// not bytes, and is dropped entirely when the process restarts — it is a tail, not a log store.
    /// </summary>
    public int LogBufferSize { get; set; } = 500;

    /// <summary>The lowest level the log panel captures. Default <see cref="LogLevel.Information"/>.</summary>
    public LogLevel LogMinimumLevel { get; set; } = LogLevel.Information;

    /// <summary>
    ///     Opens the dashboard to anyone, in Development only; anywhere else it is ignored, with a warning at the start. The dashboard shows
    ///     job payloads, mails and log lines. Outside Development it asks the <c>RaskDashboard</c> policy, and with none defined lets nobody in.
    /// </summary>
    public bool AllowAnonymousAccess { get; set; }
}
