using Rask.Core.Routing;

namespace Rask.Server;

/// <summary>
///     Server-host-only runtime limits — the WebSocket safety caps and session grace periods that
///     only the ASP.NET host has (the WASM runtime has no socket server). Configured through the
///     second callback of <c>AddRask</c>:
///     <code>
///     services.AddRask(
///         live   =&gt; live.DiffMode = LiveDiffMode.Auto,
///         server =&gt; server.MaxInboundFramesPerSecond = 500);
///     </code>
///     <c>AddRask</c> also binds the <c>Rask:Server</c> configuration section (appsettings, environment
///     variables such as <c>Rask__Server__MaxInboundFramesPerSecond</c>, user-secrets) before that callback runs, so
///     the callback wins over configuration. Every default matches the framework's prior hardcoded
///     value, so leaving this unconfigured changes nothing. The values are validated when the host
///     starts, and an out-of-range one (a negative grace period, a non-positive frame-size cap) fails
///     it with an <c>OptionsValidationException</c> naming the <c>Rask:Server</c> key, so a
///     misconfiguration fails fast at startup rather than at runtime.
///     <para>
///         Each host carries its own limits: <c>AddRask</c> projects these values into a per-host
///         <c>RaskServerLimits</c> singleton that the WebSocket endpoint resolves once per connection,
///         so two hosts in one process (or parallel tests) do not share this state.
///     </para>
/// </summary>
/// <settings section="Rask:Server" page="configuration" says="limits of the live connection, and how long a page is kept" />
public sealed class RaskServerOptions
{
    /// <summary>The largest message a browser may send over the live connection. Files take another way. Must be positive.</summary>
    public int MaxInboundFrameBytes { get; set; } = 8 * 1024 * 1024;

    /// <summary>
    ///     Maximum handler dispatches that may be queued (awaiting their turn in WS-arrival order)
    ///     before the server closes the socket with a backpressure policy violation. Each queued
    ///     dispatch holds a cloned payload, so an unbounded queue is a memory DoS. <c>0</c> disables
    ///     the cap. Default 512 — far above any legitimate burst.
    /// </summary>
    public int MaxPendingHandlers { get; set; } = 512;

    /// <summary>
    ///     Maximum inbound WebSocket messages per second on a single connection before the server
    ///     closes the socket, counted over a sliding one-second window. Bounds a small-frame CPU DoS
    ///     the size and backpressure caps miss. <c>0</c> disables the cap. Default 1000 — well above a
    ///     realistic interaction peak; tune ingress with a reverse-proxy rate limiter too.
    /// </summary>
    public int MaxInboundFramesPerSecond { get; set; } = 1000;

    /// <summary>
    ///     How long a session is retained after its WebSocket disconnects, so a reconnecting client
    ///     resumes against the same component tree. Longer survives flakier networks at the cost of
    ///     holding a DI scope + tree per disconnected client. Default 30&#160;seconds.
    /// </summary>
    public TimeSpan SessionGracePeriod { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How long a page is kept for a browser that asked for it and has not connected yet.</summary>
    public TimeSpan UnconnectedSessionGracePeriod { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     How long a page is waited for, its queries and what <c>OnMount</c> loads, before it is answered or printed.
    ///     <see cref="TimeSpan.Zero" /> disables the wait. Default 5&#160;seconds.
    /// </summary>
    /// <remarks>
    ///     A browser that opens the page waits one second at most, or this long where it is shorter: what isn't there by then is drawn as being
    ///     read and follows over the page's live connection. All the time is for what hears nothing after the answer: a search engine, a link's
    ///     preview, a check of the site, a print. Running out of it is no error: the page is served as it stands. A slow page does hold a request open for up to this long, so size it together
    ///     with the session cap — the two multiply. Bound from <c>Rask:Server:QuiescenceTimeout</c> like
    ///     the rest of these options.
    /// </remarks>
    public TimeSpan QuiescenceTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     How long a handler's work is waited for before the page is sent. <see cref="TimeSpan.Zero" /> disables
    ///     the wait. Default 150&#160;milliseconds.
    /// </summary>
    /// <remarks>
    ///     Nothing changes on screen until the handler has answered: what it sets between its awaits is not
    ///     sent while it runs, and the render after it waits for the reads its change started — a child that
    ///     loads again in <c>OnUpdated</c>, a query whose key moved — so a page change arrives as one frame,
    ///     pager and rows together. Spending the budget is not an error and cancels nothing: the page is sent
    ///     as it stands at that moment (a long save shows its "Saving…" then, not at once), the rest follows
    ///     when it arrives, and the browser is told the event is done only when it has. A handler with nothing
    ///     to wait for is answered at once. Zero turns it off: every intermediate state is sent. Bound from
    ///     <c>Rask:Server:HandlerQuiescenceTimeout</c>.
    /// </remarks>
    public TimeSpan HandlerQuiescenceTimeout { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>
    ///     Closes a connection that has sent nothing for this long; the page is kept for <see cref="SessionGracePeriod" />.
    ///     <see cref="TimeSpan.Zero" /> never does.
    /// </summary>
    public TimeSpan IdleSocketTimeout { get; set; } = TimeSpan.Zero;

    /// <summary>
    ///     Cancels the <c>CancellationToken</c> of a handler that has run this long. One that does not look at it runs on.
    ///     <see cref="TimeSpan.Zero" /> is no limit.
    /// </summary>
    public TimeSpan HandlerTimeout { get; set; } = TimeSpan.Zero;

    /// <summary>
    ///     How many bytes of events one connection may have waiting before it is closed, beside their number in
    ///     <see cref="MaxPendingHandlers" />. <c>0</c> is no limit.
    /// </summary>
    public long MaxPendingHandlerBytes { get; set; }

    /// <summary>
    ///     How long a single outbound frame may take before the socket is aborted. Default 30 s;
    ///     <c>TimeSpan.Zero</c> disables the cap.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <c>WebSocket.SendAsync</c> completes when the frame reaches the transport, not when the
    ///         client reads it — so a client that simply stops reading fills the send buffer and the send
    ///         never returns. Sends happen under the session's render lock, which also guards its teardown,
    ///         so without this one unresponsive client pins its own session indefinitely: no further
    ///         renders, and a <c>Dispose</c> that cannot complete.
    ///     </para>
    ///     <para>
    ///         On timeout the socket is aborted rather than the session discarded. The session survives for
    ///         <see cref="SessionGracePeriod" /> exactly as it would after any other drop, so a client on a
    ///         briefly-stalled link reconnects to the page it had.
    ///     </para>
    ///     <para>
    ///         The default is deliberately generous: this is a stuck-connection backstop, not a latency
    ///         budget. A slow mobile link should never trip it.
    ///     </para>
    /// </remarks>
    public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     Whether an open page is built again on a server that does not know it, after a restart or a deploy, instead of being loaded anew.
    ///     It turns the letting go of hidden tabs on and off as well.
    /// </summary>
    public bool SessionResume { get; set; } = true;

    /// <summary>How long after its server is gone a page can still be built again.</summary>
    public TimeSpan ResumeTokenLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    ///     How long a stopping server gives its open pages to finish what runs and to say goodbye. It must fit into
    ///     <c>HostOptions.ShutdownTimeout</c>. <see cref="TimeSpan.Zero" /> cuts them off at once.
    /// </summary>
    public TimeSpan ShutdownDrainTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     Whether pages are sent compressed. Turn it off when a page shows a lasting secret beside something a visitor can choose, such as a
    ///     search: the size of the answer could then give it away.
    /// </summary>
    public bool CompressPageHtml { get; set; } = true;

    /// <summary>
    ///     The sign-in page of an app that has it outside Rask, such as an older one on the same site. A page whose user is gone goes
    ///     there with its address as <c>returnUrl</c>, and so does a protected one opened with nobody signed in. A sign-in page of the
    ///     app's own wins over it.
    /// </summary>
    public string? SignInPath { get; set; }

    /// <summary>
    ///     Throws <see cref="InvalidOperationException" /> if any value is out of range. Run by the
    ///     options validation <c>AddRask</c> registers — after <c>Rask:Server</c> is bound and the
    ///     caller's <c>configureServer</c> runs, and validated on start — so a bad value (a negative
    ///     grace period that would crash <c>Task.Delay</c> and leak the session, a non-positive
    ///     frame-size cap that would abort every socket) surfaces at startup instead of at runtime.
    /// </summary>
    internal void Validate()
    {
        Require(MaxInboundFrameBytes > 0, "MaxInboundFrameBytes must be positive — a frame-size cap is mandatory.");
        Require(MaxPendingHandlers >= 0, "MaxPendingHandlers must be >= 0 (0 disables the cap).");
        Require(MaxInboundFramesPerSecond >= 0, "MaxInboundFramesPerSecond must be >= 0 (0 disables the cap).");
        Require(SessionGracePeriod > TimeSpan.Zero, "SessionGracePeriod must be positive.");
        Require(UnconnectedSessionGracePeriod > TimeSpan.Zero, "UnconnectedSessionGracePeriod must be positive.");
        Require(IdleSocketTimeout >= TimeSpan.Zero, "IdleSocketTimeout must be >= TimeSpan.Zero (Zero disables the timeout).");
        Require(HandlerTimeout >= TimeSpan.Zero, "HandlerTimeout must be >= TimeSpan.Zero (Zero disables the timeout).");
        Require(MaxPendingHandlerBytes >= 0, "MaxPendingHandlerBytes must be >= 0 (0 disables the cap).");
        Require(SendTimeout >= TimeSpan.Zero, "SendTimeout must be >= TimeSpan.Zero (Zero disables the timeout).");
        Require(
            HandlerQuiescenceTimeout >= TimeSpan.Zero && HandlerQuiescenceTimeout.TotalMilliseconds <= int.MaxValue,
            $"HandlerQuiescenceTimeout must be between TimeSpan.Zero (which disables the wait) and {TimeSpan.FromMilliseconds(int.MaxValue)}.");

        // Zero is not "off" here — SessionResume is. A zero or negative lifetime would mint records that
        // are already expired, so every reconnect would pay to build one and then be refused it.
        Require(
            !SessionResume || ResumeTokenLifetime > TimeSpan.Zero,
            "ResumeTokenLifetime must be positive. Set SessionResume = false to disable resume.");
        Require(ShutdownDrainTimeout >= TimeSpan.Zero, "ShutdownDrainTimeout must be >= TimeSpan.Zero (Zero disables the drain).");
        Require(
            SignInPath is null || string.Equals(LocalUrl.Sanitize(SignInPath), SignInPath, StringComparison.Ordinal),
            "SignInPath must be a path on this site, starting with a single '/' (\"/login\"), or null.");

        // CancellationTokenSource.CancelAfter throws above int.MaxValue milliseconds, and it would throw
        // from the shutdown path — the worst possible place to discover a bad value.
        Require(
            ShutdownDrainTimeout.TotalMilliseconds <= int.MaxValue,
            $"ShutdownDrainTimeout must be at most {TimeSpan.FromMilliseconds(int.MaxValue)}.");
    }

    private static void Require(bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidOperationException(message);
        }
    }
}
