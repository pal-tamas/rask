namespace Rask.Server.Diagnostics;

/// <summary>
///     What a running Rask app tells you: logs, metrics, traces and health checks, all with standard .NET types and all on by
///     default. You choose only where they go.
/// </summary>
/// <remarks>
///     <para><b>Logs</b></para>
///     <para>
///         Every fault of the framework reaches your <c>ILogger</c> pipeline under a category named for the part that reported it.
///         Set a level like any other: <c>"Logging": { "LogLevel": { "Rask.Live": "Warning" } }</c>.
///     </para>
///     <list type="table">
///         <listheader><term>Category</term><description>What it reports</description></listheader>
///         <item><term><c>Rask.Errors</c></term><description>every exception an <c>ErrorBoundary</c> took, with the reference the
///             visitor's error page shows</description></item>
///         <item><term><c>Rask.Lifecycle</c></term><description>a lifecycle hook or a <c>Dispose</c> that threw where no boundary
///             caught it</description></item>
///         <item><term><c>Rask.Diff</c></term><description>a duplicate sibling <c>Key</c></description></item>
///         <item><term><c>Rask.Live</c></term><description>a handler, navigation or JS call that failed, a malformed frame, a page
///             refused at <c>MaxSessions</c></description></item>
///         <item><term><c>Rask.JsInvoke</c>, <c>Rask.HotReload</c></term><description>a JavaScript call whose failure could not
///             be handed back, and a hot reload that failed</description></item>
///     </list>
///     <para>
///         Why a tab showed "Reconnecting…" or reloaded: set <c>Rask.Live</c> to <c>Debug</c> for the time you look. Every
///         connection and session then logs its opening, attaching, closing and removal, numbered so you can pair them, and never
///         a cookie or a value. A close by <c>client</c> with 1001 is a tab going away; one by <c>timeout</c> is a safety cap.
///         Turn it off again: it is a line for every connection. <see href="https://rask.sh/docs/guides/logging/">The log</see>
///         keeps the same lines in a database of their own.
///     </para>
///     <para><b>Metrics</b></para>
///     <para>
///         The meter is <c>Rask.Server</c> (<c>RaskTelemetry.MeterName</c>), and the batteries publish on <c>Rask.Jobs</c>,
///         <c>Rask.Outbox</c>, <c>Rask.Mail</c>, <c>Rask.Logging</c> and <c>Rask.Data</c>. Nothing is measured until a listener
///         attaches.
///     </para>
///     <list type="table">
///         <listheader><term>Instrument</term><description>Meaning</description></listheader>
///         <item><term><c>rask.sessions.created</c> · <c>rejected</c> · <c>evicted</c></term><description>sessions made, refused
///             at <c>MaxSessions</c>, removed</description></item>
///         <item><term><c>rask.sessions.active</c> · <c>connected</c></term><description>sessions held, and those with a socket:
///             the people looking at the app</description></item>
///         <item><term><c>rask.handlers.dispatched</c> · <c>faulted</c> · <c>timedout</c> · <c>stale</c></term><description>events
///             run, those that threw, those cut by <c>HandlerTimeout</c>, and those that ran nothing because the page changed.
///             A steady stream of stale is dropped clicks</description></item>
///         <item><term><c>rask.handler.duration</c> · <c>rask.render.duration</c> · <c>rask.payload.bytes</c></term><description>
///             milliseconds for your handler and for a render, and the size of a frame sent</description></item>
///         <item><term><c>rask.ws.frames.rejected</c></term><description>frames refused, tagged <c>reason</c>: <c>size</c>,
///             <c>rate</c>, <c>backlog</c>, <c>idle</c>, <c>hello</c></description></item>
///         <item><term><c>rask.sessions.resumed</c> · <c>resume_rejected</c> · <c>hibernated</c></term><description>pages rebuilt
///             from the browser's record, records refused (tagged <c>reason</c>), and sessions of a hidden tab let go</description></item>
///         <item><term><c>rask.shutdown.sessions.abandoned</c></term><description>sessions still connected when the drain ran
///             out</description></item>
///         <item><term><c>rask.jobs.*</c>, <c>rask.outbox.*</c>, <c>rask.mail.*</c></term><description><c>processed</c>,
///             <c>failed</c>, <c>deadlettered</c>, <c>interrupted</c> (cut by a shutdown, run again), <c>duration</c>; gauges
///             <c>pending</c> and <c>deadletters</c>. Jobs add <c>stopped</c></description></item>
///         <item><term><c>rask.logs.written</c> · <c>dropped</c> · <c>purged</c> · <c>stored</c></term><description>log entries
///             kept, discarded because the buffer was full, removed by retention, held now</description></item>
///     </list>
///     <para>
///         Alert on <c>rask.jobs.deadletters</c>, <c>rask.outbox.deadletters</c> and <c>rask.mail.deadletters</c>: delivery
///         retries, so a queue that retries itself to death still shows a healthy <c>processed</c>. Alert on
///         <c>rask.logs.dropped</c> (the stored log is incomplete) and on a spike of
///         <c>rask.sessions.resume_rejected{reason=unprotect}</c> after a deploy (the data-protection keys did not survive, so
///         every visitor got a reload). A nonzero <c>rask.shutdown.sessions.abandoned</c> or <c>rask.*.interrupted</c> says the
///         stop budget is shorter than your work.
///     </para>
///     <para><b>Traces</b></para>
///     <para>
///         Each event handler runs in an <c>Activity</c> named <c>rask.handler.dispatch</c> on the source <c>Rask.Server</c>
///         (<c>RaskTelemetry.ActivitySourceName</c>), tagged <c>rask.handler.id</c> and marked <c>Error</c> when the handler throws.
///     </para>
///     <para><b>Health checks</b></para>
///     <para>
///         A <c>RaskApp</c> answers <c>/health</c> (<c>c.HealthPath</c> moves it): the endpoint <c>rask deploy</c> probes before
///         it moves traffic. A host wired by hand calls <c>services.AddHealthChecks().AddRaskLiveSessions()</c> and
///         <c>app.MapHealthChecks("/health")</c>. That registers two checks:
///     </para>
///     <list type="table">
///         <listheader><term>Check</term><description>Says</description></listheader>
///         <item><term>Capacity, tag <c>live</c></term><description><c>Healthy</c> below 80% of <c>MaxSessions</c> and of the
///             memory limit, <c>Degraded</c> at either, <c>Unhealthy</c> at <c>MaxSessions</c> (new pages get <c>503</c>) or at 92%
///             of memory</description></item>
///         <item><term>Readiness, tag <c>ready</c></term><description><c>Unhealthy</c> from the moment a graceful shutdown begins,
///             so a load balancer stops sending visitors</description></item>
///     </list>
///     <para>
///         <c>MapRaskVersion()</c> answers <c>GET /version</c> with the release that <c>rask deploy</c> named. It is anonymous and
///         not mapped for you, since it tells anyone which build is live; map it outside any <c>/api</c> group.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Exporting only the server meter, or watching only the status code. With OpenTelemetry every meter and the activity
///         source are added by name, and the dead-letter gauges are on the batteries' meters. <c>Degraded</c> answers <c>200</c>:
///         read the body, or alert on <c>rask.sessions.active</c> against <c>MaxSessions</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using System.Diagnostics.Metrics;
///
/// public static class DeadLetterWatch
/// {
///     // Reads the dead-letter gauge of the job queue; an exporter's AddMeter("Rask.Jobs") does the same for you.
///     public static MeterListener Start(Action<int> report)
///     {
///         var listener = new MeterListener();
///         listener.InstrumentPublished = (instrument, l) =>
///         {
///             if (instrument.Meter.Name == "Rask.Jobs" && instrument.Name == "rask.jobs.deadletters")
///             {
///                 l.EnableMeasurementEvents(instrument);
///             }
///         };
///         listener.SetMeasurementEventCallback<int>((_, value, _, _) => report(value));
///         listener.Start();
///         return listener;
///     }
/// }
///     ]]></code>
///     <code lang="bash"><![CDATA[
/// dotnet-counters monitor --counters Rask.Server,Rask.Jobs,Rask.Outbox,Rask.Mail --process-id <pid>
///     ]]></code>
/// </example>
/// <page address="observability" title="Observability" group="Deploy &amp; operate" order="10" steps="none" search="Metrics, logs and traces of a .NET app: OpenTelemetry" description="The log categories, metrics, traces and health checks a Rask app publishes, which ones to alert on, and how to send them to OpenTelemetry or dotnet-counters." />
public static class RaskTelemetry
{
    /// <summary>The <see cref="System.Diagnostics.Metrics.Meter" /> name for all Rask server metrics.</summary>
    public const string MeterName = "Rask.Server";

    /// <summary>The <see cref="System.Diagnostics.ActivitySource" /> name for Rask server traces.</summary>
    public const string ActivitySourceName = "Rask.Server";
}
