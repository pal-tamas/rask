using System.Net.WebSockets;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;
using Rask.Server.Transport;

namespace Rask.Server.Tests.Live;

/// <summary>
///     A connection that goes while a send waits for the render lock, or while its own send is in flight: the send is
///     dropped as the next connection's to make, and nothing is thrown at whatever asked for it. Each window is held open
///     by a send the test lets go of, never by timing: the out-of-band send that holds the render lock waits on a gate
///     the test opens.
/// </summary>
public sealed class ConnectionGoesUnderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A connection whose sends wait on a gate the test opens, or fail as it says.</summary>
    private sealed class GatedTransport : ILiveTransport
    {
        private TaskCompletionSource? _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsOpen { get; set; } = true;

        public ConnectionRecord Record { get; } = new(0, "test", 0);

        public List<string> Sent { get; } = [];

        /// <summary>The next send fails with this, and the connection is closed first when it says so.</summary>
        public (Exception Error, bool Closes)? Failing { get; set; }

        public ValueTask SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct)
        {
            if (Failing is var (error, closes))
            {
                IsOpen = !closes && IsOpen;
                return ValueTask.FromException(error);
            }

            Sent.Add(System.Text.Encoding.UTF8.GetString(frame.Span));
            return _gate is { } gate ? new ValueTask(gate.Task) : ValueTask.CompletedTask;
        }

        /// <summary>Lets the send waiting at the gate finish, and every later one go through at once.</summary>
        public void Open()
        {
            var gate = _gate;
            _gate = null;
            gate?.SetResult();
        }

        /// <summary>Fails the send waiting at the gate, as a connection that went under it does.</summary>
        public void FailWaiting(Exception error)
        {
            var gate = _gate;
            _gate = null;
            gate?.SetException(error);
        }

        public Task CloseAsync(LiveTransportClose reason, string description, CancellationToken ct)
        {
            IsOpen = false;
            return Task.CompletedTask;
        }

        public void Abort() => IsOpen = false;
    }

    /// <summary>
    ///     A connection that attaches between a render request's look and its note: closed to the first read, open to every
    ///     read after it — the reconnect that lands while the request decides it has nobody to send to.
    /// </summary>
    private sealed class OpeningTransport : ILiveTransport
    {
        private int _reads;

        public bool IsOpen => Interlocked.Increment(ref _reads) > 1;

        public ConnectionRecord Record { get; } = new(0, "test", 0);

        public List<string> Sent { get; } = [];

        public ValueTask SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct)
        {
            Sent.Add(System.Text.Encoding.UTF8.GetString(frame.Span));
            return ValueTask.CompletedTask;
        }

        public Task CloseAsync(LiveTransportClose reason, string description, CancellationToken ct) => Task.CompletedTask;

        public void Abort()
        {
        }
    }

    private static async Task<(RaskTestHost Host, LiveSession Session)> Started(Action<RaskServerOptions>? server = null)
    {
        var host = RaskTestHost.Create<TestApp>(configureServer: server);
        var id = MarkupAssert.SessionId(await host.Http.GetStringAsync("/start", Ct));
        return (host, host.Store.Peek(id)!);
    }

    [Fact]
    public async Task An_out_of_band_send_whose_connection_closes_while_it_waits_for_the_render_lock_is_not_written()
    {
        var (host, session) = await Started();
        using var _ = host;
        var transport = new GatedTransport();
        session.AttachTransport(transport, CancellationToken.None);
        var holding = session.SendOutOfBandAsync("holding"u8.ToArray());
        var waiting = session.SendOutOfBandAsync("waiting"u8.ToArray());

        transport.IsOpen = false;
        transport.Open();

        Assert.True(await holding);
        Assert.False(await waiting);
        Assert.Equal(["holding"], transport.Sent);
    }

    // How a connection that went under fails a send: a closed WebSocket, an ended event stream, a disposed socket.
    private static Exception WentUnder(string how) => how switch
    {
        "socket" => new WebSocketException("the client went away"),
        "stream" => new IOException("the event stream ended"),
        _ => new ObjectDisposedException("socket"),
    };

    [Theory]
    [InlineData("socket")]
    [InlineData("stream")]
    [InlineData("disposed")]
    public async Task An_out_of_band_send_its_connection_goes_under_answers_that_nothing_was_sent(string how)
    {
        var (host, session) = await Started();
        using var _ = host;
        var transport = new GatedTransport { Failing = (WentUnder(how), Closes: true) };
        session.AttachTransport(transport, CancellationToken.None);

        var sent = await session.SendOutOfBandAsync("too late"u8.ToArray());

        Assert.False(sent);
        Assert.False(session.HasOpenTransport);
    }

    [Fact]
    public async Task A_send_that_fails_on_a_connection_still_open_is_the_callers_failure()
    {
        var (host, session) = await Started();
        using var _ = host;
        var transport = new GatedTransport { Failing = (new WebSocketException("a broken frame"), Closes: false) };
        session.AttachTransport(transport, CancellationToken.None);

        var failed = await Record.ExceptionAsync(() => session.SendOutOfBandAsync("frame"u8.ToArray()));

        Assert.IsType<WebSocketException>(failed);
        Assert.True(session.HasOpenTransport);
    }

    [Fact]
    public async Task A_published_events_render_whose_connection_goes_while_it_waits_ends_quietly_and_the_next_connection_is_sent_it()
    {
        var (host, session) = await Started();
        using var _ = host;
        using var socket = new CancellationTokenSource();
        var first = new GatedTransport();
        session.AttachTransport(first, socket.Token);
        var holding = session.SendOutOfBandAsync("holding"u8.ToArray());
        var delivery = session.RunDeliveriesAsync(static () => Task.CompletedTask);

        first.IsOpen = false;
        await socket.CancelAsync();
        first.FailWaiting(new WebSocketException("the client went away"));
        var ended = await Record.ExceptionAsync(() => delivery);
        var held = await holding;
        var second = new GatedTransport();
        second.Open();
        session.AttachTransport(second, CancellationToken.None);
        await session.FlushPendingRenderAsync();

        Assert.Null(ended);
        Assert.False(held);
        Assert.NotEmpty(second.Sent);
    }

    [Fact]
    public async Task A_render_asked_for_as_a_connection_attaches_between_its_look_and_its_note_is_sent_to_it()
    {
        var (host, session) = await Started();
        using var _ = host;
        var earlier = new GatedTransport();
        earlier.Open();
        session.AttachTransport(earlier, CancellationToken.None);
        session.DetachTransport(earlier);
        var attaching = new OpeningTransport();
        session.AttachTransport(attaching, CancellationToken.None);

        await session.RequestRender();

        Assert.NotEmpty(attaching.Sent);
    }

    [Fact]
    public async Task A_repaint_whose_connection_was_cancelled_under_it_ends_quietly()
    {
        var (host, session) = await Started();
        using var _ = host;
        var transport = new GatedTransport();
        transport.Open();
        session.AttachTransport(transport, new CancellationToken(canceled: true));

        var repainted = await Record.ExceptionAsync(session.RepaintMidFlightAsync);

        Assert.Null(repainted);
        Assert.Empty(transport.Sent);
    }

    [Fact]
    public async Task A_repaint_a_handler_asks_for_after_its_session_was_disposed_ends_quietly()
    {
        var (host, session) = await Started();
        using var _ = host;
        var transport = new GatedTransport();
        transport.Open();
        await host.Store.RemoveAsync(session.Id);
        session.AttachTransport(transport, CancellationToken.None);

        var repainted = await Record.ExceptionAsync(session.RepaintMidFlightAsync);

        Assert.Null(repainted);
        Assert.Empty(transport.Sent);
    }

    [Fact]
    public async Task A_repaint_whose_session_is_disposed_while_its_frame_is_on_the_wire_ends_quietly()
    {
        var (host, session) = await Started();
        using var _ = host;
        var earlier = new GatedTransport();
        earlier.Open();
        session.AttachTransport(earlier, CancellationToken.None);
        var transport = new GatedTransport();
        session.AttachTransport(transport, CancellationToken.None);
        var repaint = session.RepaintMidFlightAsync();
        var removal = host.Store.RemoveAsync(session.Id);

        transport.FailWaiting(new ObjectDisposedException("socket"));
        var repainted = await Record.ExceptionAsync(() => repaint);
        await removal;

        Assert.Null(repainted);
        Assert.Single(transport.Sent);
        Assert.True(session.IsDisposed);
    }

    /// <summary>A browser socket that closed before it could be told anything.</summary>
    private sealed class ClosedSocket : WebSocket
    {
        public override WebSocketCloseStatus? CloseStatus => WebSocketCloseStatus.EndpointUnavailable;

        public override string? CloseStatusDescription => "gone";

        public override WebSocketState State => WebSocketState.Aborted;

        public override string? SubProtocol => null;

        public override void Abort()
        {
        }

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public override void Dispose()
        {
        }

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
            throw new WebSocketException("the client went away");

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            throw new WebSocketException("the client went away");
    }

    [Fact]
    public async Task A_socket_that_closed_before_it_could_be_told_its_session_is_unknown_is_let_go_quietly()
    {
        using var socket = new ClosedSocket();

        var told = await Record.ExceptionAsync(() => RaskEndpointExtensions.SendSessionUnknownAsync(socket, CancellationToken.None));

        Assert.Null(told);
    }

    [Fact]
    public async Task A_session_offers_a_resume_record_only_while_it_lives_with_resume_on_and_its_state_within_budget()
    {
        var (host, session) = await Started();
        using var _ = host;
        var (offHost, offSession) = await Started(static server => server.SessionResume = false);
        using var __ = offHost;
        var (overHost, overSession) = await Started();
        using var ___ = overHost;
        var (goneHost, goneSession) = await Started();
        using var ____ = goneHost;
        var bag = overSession.Services.GetRequiredService<PersistentState>();
        bag.MaxBytes = 1;
        bag.Restore([new KeyValuePair<string, byte[]>("draft", new byte[16])]);
        await goneHost.Store.RemoveAsync(goneSession.Id);

        var live = session.FirstPageResumeToken();
        var off = offSession.FirstPageResumeToken();
        var over = overSession.FirstPageResumeToken();
        var gone = goneSession.FirstPageResumeToken();

        Assert.False(string.IsNullOrEmpty(live));
        Assert.Null(off);
        Assert.Null(over);
        Assert.Null(gone);
    }
}
