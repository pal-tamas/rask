using System.Net;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Server.Diagnostics;
using Rask.Server.Tests.Diagnostics;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.WebSockets;

/// <summary>
///     The graceful shutdown drain. What shipped before aborted every socket the instant
///     <c>ApplicationStopping</c> fired: no close frame, so the browser saw an abnormal 1006 closure,
///     read the replacement process's <c>session/unknown</c> reply as an idle timeout, and told the user
///     "Your session timed out" on what the docs call a zero-downtime deploy.
/// </summary>
public class ShutdownDrainTests
{
    // Room for the close to be queued on a loaded machine. Free when nothing is wrong: every client here answers
    // the server's close, so the drain ends on the handshake, not on this budget (#1138).
    private static readonly Action<RaskServerOptions> RoomToClose = o => o.ShutdownDrainTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public void A_host_disposed_while_its_drain_waits_ends_the_drain_s_backstop_before_the_dispose_returns()
    {
        var host = RaskTestHost.Create<TestApp>(configureServer: o => o.ShutdownDrainTimeout = TimeSpan.FromMinutes(5));
        var drain = host.Services.GetServices<IHostedService>().OfType<RaskDrainService>().Single();
        host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        host.Dispose();

        Assert.True(drain.Backstop.IsCompleted);
    }

    [Fact]
    public void The_shutdown_frame_has_the_exact_shape_the_client_branches_on()
    {
        // Asserted as a whole literal for the same reason as the hot-reload frame: rask.js switches on
        // `data.type` as a literal string, so a rename on either side would leave both halves compiling
        // and silently restore the old, wrong behaviour.
        Assert.Equal("""{"type":"shutdown","status":"draining"}""", LivePayload.ServerShutdownJson);
        Assert.Equal(
            LivePayload.ServerShutdownJson,
            Encoding.UTF8.GetString(LivePayload.ServerShutdownFrame));
    }

    [Theory]
    [MemberData(nameof(LiveTestConnection.Transports), MemberType = typeof(LiveTestConnection))]
    public async Task A_connected_client_is_told_the_server_is_going_away(LiveTransportKind transport)
    {
        using var host = RaskTestHost.Create<TestApp>(configureServer: RoomToClose);
        await using var ws = await ConnectAsync(host, transport);

        await host.StopAsync();

        Assert.Equal(LivePayload.ServerShutdownJson, await ws.ReceiveTextAsync());
    }

    [Fact]
    public async Task The_socket_is_closed_with_going_away_not_aborted()
    {
        using var host = RaskTestHost.Create<TestApp>(configureServer: RoomToClose);
        using var ws = await ConnectAsync(host);
        var ending = ws.ReadUntilServerClosesAsync(TimeSpan.FromSeconds(5));

        await host.StopAsync();
        var (frames, status, reason) = await ending;

        // The announcement rides the same render lock as the close, and TCP preserves order, so the
        // frame is always ahead of the close on the wire.
        Assert.Equal(LivePayload.ServerShutdownJson, frames.FirstOrDefault());
        Assert.Equal(WebSocketCloseStatus.EndpointUnavailable, status);
        Assert.Equal("server-shutdown", reason);
    }

    [Theory]
    [MemberData(nameof(LiveTestConnection.Transports), MemberType = typeof(LiveTestConnection))]
    public async Task The_connection_ends_by_saying_the_server_is_going_away(LiveTransportKind transport)
    {
        // What the browser branches on once the frame is past: a socket's close description, or the stream's
        // close event. An HTTP response that merely stops reads as a dropped link and backs off, so the stream
        // must say it — and a drain that aborted instead would give no reason on either transport.
        using var host = RaskTestHost.Create<TestApp>(configureServer: RoomToClose);
        await using var ws = await ConnectAsync(host, transport);

        await host.StopAsync();

        Assert.Equal(LivePayload.ServerShutdownJson, await ws.ReceiveTextAsync());
        Assert.Equal("server-shutdown", await ws.TryReceiveCloseReasonAsync(LiveFrames.HangCeiling));
    }

    [Fact]
    public async Task An_in_flight_handler_finishes_instead_of_being_cancelled_mid_call()
    {
        // The regression that matters most behind the UI: a click that is mid-SaveChangesAsync used to
        // be cancelled and dropped, because the socket's token was ApplicationStopping itself.
        DrainGateApp.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // A budget with room for the handler. RaskTestHost gives every host 200ms, and this test releases its handler
        // only after 150ms of asserting the stop is still waiting — leaving the handler ~50ms to finish and count
        // itself out before the drain gives up, which a loaded machine sometimes misses (the stop returns with
        // PendingHandlers still 1). One second gives it ~850ms. Kept that small on purpose: this test's client never
        // answers the server's close, so the drain's socket step waits out whatever budget remains, and every second
        // here is a second of the one-minute gate.
        using var host = RaskTestHost.Create<DrainGateApp>(
            configureServer: o => o.ShutdownDrainTimeout = TimeSpan.FromSeconds(1));
        var html = await host.Http.GetStringAsync("/start", TestContext.Current.CancellationToken);
        var sessionId = MarkupAssert.SessionId(html);
        var handlerId = MarkupAssert.FirstHandlerId(html);

        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);

        var session = host.Store.Get(sessionId)!;
        await ws.SendJsonAsync(new { id = handlerId }, ct: TestContext.Current.CancellationToken);
        await WaitFor.True(() => session.PendingHandlers > 0);

        var stop = host.StopAsync();

        // The drain is settling on this handler, so the stop must not have completed yet.
        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.False(stop.IsCompleted);

        DrainGateApp.Gate.SetResult();
        await stop;

        Assert.Equal(0, session.PendingHandlers);
    }

    [Theory]
    [MemberData(nameof(LiveTestConnection.Transports), MemberType = typeof(LiveTestConnection))]
    public async Task Sessions_are_disposed_by_the_time_the_stop_returns(LiveTransportKind transport)
    {
        // Not "eventually, via container teardown" — the old path fired an unawaited RemoveAsync, so a
        // component's async unmount raced process exit with nobody observing it. A stream counts in the drain
        // exactly as a socket does, so the stop waits for it too.
        using var host = RaskTestHost.Create<TestApp>(configureServer: RoomToClose);
        await using var ws = await ConnectAsync(host, transport);
        Assert.Equal(1, host.Store.Count);

        await host.StopAsync();

        Assert.Equal(0, host.Store.Count);
    }

    [Fact]
    public async Task A_handler_that_never_returns_costs_the_budget_not_the_shutdown()
    {
        // Own app again, not HangingApp: HandlerBackpressureTests owns that static gate, and xUnit runs the
        // two classes in parallel.
        DrainGateApp.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var host = RaskTestHost.Create<DrainGateApp>(
                configureServer: o => o.ShutdownDrainTimeout = TimeSpan.FromMilliseconds(200));
            var html = await host.Http.GetStringAsync("/start", TestContext.Current.CancellationToken);
            var sessionId = MarkupAssert.SessionId(html);
            var handlerId = MarkupAssert.FirstHandlerId(html);

            using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
            await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
            await ws.AttachedAsync(host, sessionId);
            await ws.SendJsonAsync(new { id = handlerId }, ct: TestContext.Current.CancellationToken);

            var session = host.Store.Get(sessionId)!;
            await WaitFor.True(() => session.PendingHandlers > 0);

            var started = Environment.TickCount64;
            await host.StopAsync();

            // The backstop is what bounds this: the budget elapses, the socket is aborted, teardown runs.
            Assert.True(Environment.TickCount64 - started < 5_000,
                "a wedged handler must not hold the host open past the drain budget");
            Assert.Equal(0, host.Store.Count);
        }
        finally
        {
            DrainGateApp.Gate.TrySetResult();
        }
    }

    // A handler still running when the drain gives up outlives its session. What it did is done; the render
    // that would follow it has no session left to render, and that is not the handler throwing.
    [Fact]
    public async Task A_handler_that_outlives_the_drain_is_not_reported_as_having_thrown()
    {
        DrainGateApp.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DrainGateApp.Parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = RaskTestHost.Create<DrainGateApp>(
            configureServer: o => o.ShutdownDrainTimeout = TimeSpan.FromMilliseconds(200));
        using var faults = MeterCapture.For(host.Store.Metrics!.Meter);
        var html = await host.Http.GetStringAsync("/start", TestContext.Current.CancellationToken);
        var sessionId = MarkupAssert.SessionId(html);
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        await ws.SendJsonAsync(new { id = MarkupAssert.FirstHandlerId(html) }, ct: TestContext.Current.CancellationToken);
        await DrainGateApp.Parked.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
        var session = host.Store.Get(sessionId)!;
        // The handler parks inside the call that puts its dispatch on the chain: until that call is back, the
        // chain's tail is still the finished one before it, and waiting on that would prove nothing.
        await WaitFor.True(() => !session.LastHandlerTask.IsCompleted, "the dispatch is on the chain");
        var dispatch = session.LastHandlerTask;

        await host.StopAsync();
        DrainGateApp.Gate.TrySetResult();
        await dispatch.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        Assert.True(session.IsDisposed);
        Assert.Equal(0, faults.Counter("rask.handlers.faulted"));
    }

    /// <summary>
    ///     A client that has stopped reading must not be able to hold the shutdown announcement past the
    ///     drain budget.
    /// </summary>
    /// <remarks>
    ///     The announcement is bounded per-send by <c>SendTimeout</c> — 30 seconds by default, which is
    ///     longer than the drain budget, longer than <c>HostOptions.ShutdownTimeout</c>, and long enough
    ///     for <c>rask deploy</c>'s <c>SIGKILL</c> to land in the middle of a SQLite checkpoint. So the
    ///     announcement is bounded by the budget as well. This is an interaction between two changes that
    ///     do not touch the same file, which is exactly the kind nothing else would catch.
    /// </remarks>
    [Fact]
    public async Task A_client_that_stopped_reading_cannot_hold_the_announcement_past_the_budget()
    {
        using var host = RaskTestHost.Create<TestApp>(
            configureServer: o =>
            {
                o.ShutdownDrainTimeout = TimeSpan.FromMilliseconds(200);
                // Deliberately far longer than the budget: the point is that the budget wins.
                o.SendTimeout = TimeSpan.FromSeconds(30);
            });

        var session = host.Store.Create(sp => new TestApp(sp.GetRequiredService<RouteState>()));
        var socket = new StallingWebSocket();
        session.AttachSocket(socket, CancellationToken.None);

        var started = Environment.TickCount64;
        await host.StopAsync();

        Assert.True(Environment.TickCount64 - started < 10_000,
            "the drain waited on a stalled client's send instead of its own budget");
    }

    [Fact]
    public async Task A_draining_host_refuses_new_sessions_and_says_to_retry_at_once()
    {
        using var host = RaskTestHost.Create<TestApp>();
        await host.StopAsync();

        var response = await host.Http.GetAsync("/start", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        // Distinct from the capacity 503's Retry-After: 5 — the replacement instance is already up.
        Assert.Equal("1", response.Headers.GetValues("Retry-After").Single());
        Assert.Equal(0, host.Store.Count);
    }

    [Fact]
    public async Task Readiness_goes_unhealthy_while_draining_but_capacity_still_reports_capacity()
    {
        using var host = RaskTestHost.Create<TestApp>();
        var drain = host.Services.GetRequiredService<RaskDrainCoordinator>();
        var readiness = new RaskReadinessHealthCheck(drain);
        var context = new HealthCheckContext();

        Assert.Equal(HealthStatus.Healthy, (await readiness.CheckHealthAsync(context, TestContext.Current.CancellationToken)).Status);

        await host.StopAsync();

        Assert.Equal(HealthStatus.Unhealthy, (await readiness.CheckHealthAsync(context, TestContext.Current.CancellationToken)).Status);

        // The capacity check keeps its own meaning — an empty store is not "at capacity".
        //
        // The memory reading is pinned because it is a property of the MACHINE, not of the store: the
        // check judges memory FIRST and lets it outrank the session count, by design, so on a host
        // already past DegradedMemoryLoad an empty store reports Degraded and this assertion failed on
        // load rather than on anything it meant to test (#732).
        var capacity = new RaskLiveHealthCheck(host.Store) { MemoryLoadReader = () => 0.0 };

        Assert.Equal(HealthStatus.Healthy, (await capacity.CheckHealthAsync(context, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task The_health_endpoint_answers_503_while_draining()
    {
        // Probed through the real pipeline, not by constructing the check: the health-check
        // infrastructure activates checks through ActivatorUtilities, which only sees public
        // constructors. A direct-construction test passes happily while every actual probe throws.
        //
        // The capacity check's memory reading is pinned, as in the test above: it is the MACHINE's, and a runner
        // already past DegradedMemoryLoad answered "Degraded" before the drain began (#732). Pinned through the
        // registration's own factory, so the probe still goes through the real pipeline.
        using var host = RaskTestHost.Create<TestApp>(
            configureServices: s =>
            {
                s.AddHealthChecks().AddRaskLiveSessions();
                s.Configure<HealthCheckServiceOptions>(options =>
                {
                    var capacity = options.Registrations.Single(r => r.Name == "rask_live_sessions");
                    capacity.Factory = sp => new RaskLiveHealthCheck(sp.GetRequiredService<LiveSessionStore>())
                    {
                        MemoryLoadReader = () => 0.0,
                    };
                });
            },
            configureMiddleware: app => app.UseHealthChecks("/health"));

        var before = await host.Http.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal("Healthy", await before.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        await host.StopAsync();

        var during = await host.Http.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, during.StatusCode);
    }

    [Fact]
    public async Task The_drain_still_works_when_hosted_services_stop_concurrently()
    {
        // The scaffold sets HostOptions.ServicesStopConcurrently = true so the batteries' shutdown grace
        // periods overlap this drain instead of summing ahead of it. That removes the reverse-registration
        // stop ORDER the drain would otherwise lean on — so this pins that it doesn't need it. It works
        // because Kestrel's own StopAsync waits for in-flight requests, and a WebSocket is an in-flight
        // request: the drain runs while Kestrel waits.
        using var host = RaskTestHost.Create<TestApp>(
            configureServices: s => s.Configure<HostOptions>(o => o.ServicesStopConcurrently = true),
            configureServer: RoomToClose);
        using var ws = await ConnectAsync(host);
        var ending = ws.ReadUntilServerClosesAsync(TimeSpan.FromSeconds(5));

        await host.StopAsync();
        var (frames, status, _) = await ending;

        Assert.Equal(LivePayload.ServerShutdownJson, frames.FirstOrDefault());
        Assert.Equal(WebSocketCloseStatus.EndpointUnavailable, status);
        Assert.Equal(0, host.Store.Count);
    }

    [Fact]
    public async Task A_zero_budget_disables_the_drain_and_restores_the_old_abort()
    {
        // The documented opt-out. Worth pinning: it is the escape hatch for anyone whose shutdown the
        // drain would otherwise lengthen, and it is easy to break without noticing.
        using var host = RaskTestHost.Create<TestApp>(
            configureServer: o => o.ShutdownDrainTimeout = TimeSpan.Zero);
        using var ws = await ConnectAsync(host);

        await host.StopAsync();

        Assert.Null(await ws.TryReceiveCloseAsync(TimeSpan.FromSeconds(2)));
    }

    private static async Task<ILiveTestConnection> ConnectAsync(RaskTestHost host, LiveTransportKind transport)
    {
        var sessionId = MarkupAssert.SessionId(await host.Http.GetStringAsync("/start"));
        var connection = await LiveTestConnection.OpenAsync(host, transport, sessionId);
        await WaitFor.True(() => host.Store.ConnectedCount > 0);
        return connection;
    }

    private static async Task<WebSocket> ConnectAsync(RaskTestHost host)
    {
        var sessionId = MarkupAssert.SessionId(await host.Http.GetStringAsync("/start"));
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId });
        await WaitFor.True(() => host.Store.ConnectedCount > 0);
        return ws;
    }
}
