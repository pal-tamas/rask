using System.Collections.Concurrent;
using System.Security.Claims;
using Rask.Server.Transport;

namespace Rask.Server.DataMode;

/// <summary>
///     One page's data channel: the user it was opened by, the connection it answers on, and the calls it is
///     running. Outlives a dropped connection by the grace period, so the page's next connection finds its calls.
/// </summary>
/// <remarks>
///     No render tree, no diff: what it holds is calls. A reply goes to whichever connection is attached when the
///     call finishes — the one the call came on, or the one the page reconnected with — and to none while the page
///     has none; the page sends that call again when it reconnects.
/// </remarks>
internal sealed class DataSession(string id, ClaimsPrincipal user, string? userKey) : IDisposable
{
    private readonly ConcurrentDictionary<long, Running> _running = new();
    private readonly SemaphoreSlim _send = new(1, 1);
    private readonly Lock _gate = new();
    private ILiveTransport? _transport;
    private Task _writes = Task.CompletedTask;
    private long _runningBytes;
    private CancellationTokenSource? _expiry;
    private long _windowStart = Environment.TickCount64;
    private int _framesInWindow;

    /// <summary>What a page's later hello names to come back to this channel.</summary>
    public string Id { get; } = id;

    /// <summary>The user the channel was opened by.</summary>
    public ClaimsPrincipal User { get; } = user;

    /// <summary>Who <see cref="User" /> is, for keys that must be nobody else's.</summary>
    public string? UserKey { get; } = userKey;

    /// <summary>The piece size a reply is cut to (the page's <c>limit</c>).</summary>
    public int PieceChars { get; private set; } = DataFrames.DefaultPieceChars;

    /// <summary>One POST at a time, so a batch's frames reach the channel in the order the page sent them.</summary>
    public SemaphoreSlim Inbound { get; } = new(1, 1);

    /// <summary>How many calls are running or waiting their turn.</summary>
    public int RunningCount => _running.Count;

    /// <summary>The bytes the running calls were sent in.</summary>
    public long RunningBytes => Interlocked.Read(ref _runningBytes);

    /// <summary>Makes <paramref name="transport" /> the connection this channel answers on, ending the one before.</summary>
    public void Attach(ILiveTransport transport, int pieceChars)
    {
        ILiveTransport? before;
        lock (_gate)
        {
            before = _transport;
            _transport = transport;
            PieceChars = pieceChars;
            _expiry?.Cancel();
            _expiry?.Dispose();
            _expiry = null;
        }

        if (before is not null && !ReferenceEquals(before, transport))
        {
            before.Abort();
        }
    }

    /// <summary>
    ///     Lets go of <paramref name="transport" /> when it is still the attached one, returning a token that trips when
    ///     the page's next connection attaches — or null when another connection has already taken over.
    /// </summary>
    public CancellationToken? Detach(ILiveTransport transport)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_transport, transport))
            {
                return null;
            }

            _transport = null;
            _expiry = new CancellationTokenSource();
            return _expiry.Token;
        }
    }

    /// <summary>The stream of <paramref name="generation" />, when it is the one attached.</summary>
    public SseTransport? Stream(string? generation)
    {
        lock (_gate)
        {
            return _transport is SseTransport stream
                   && string.Equals(generation, stream.Generation.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                ? stream
                : null;
        }
    }

    /// <summary>Whether nothing attached since <paramref name="expiry" /> was handed out.</summary>
    public bool StillDetached(CancellationToken expiry)
    {
        lock (_gate)
        {
            return _transport is null && _expiry is { } current && current.Token == expiry;
        }
    }

    /// <summary>
    ///     Starts tracking call <paramref name="id" />, or returns null — with the one already running as
    ///     <paramref name="already" /> — when the page sent it again while it still runs.
    /// </summary>
    public Running? Start(long id, long bytes, bool write, out Running? already)
    {
        var running = new Running(write, bytes);
        if (!_running.TryAdd(id, running))
        {
            running.Dispose();
            already = _running.GetValueOrDefault(id);
            return null;
        }

        already = null;
        Interlocked.Add(ref _runningBytes, bytes);
        return running;
    }

    /// <summary>Stops tracking call <paramref name="id" />.</summary>
    public void Finish(long id, Running running)
    {
        if (_running.TryRemove(new KeyValuePair<long, Running>(id, running)))
        {
            Interlocked.Add(ref _runningBytes, -running.Bytes);
        }

        running.Dispose();
    }

    /// <summary>Cancels call <paramref name="id" />: it is answered with nothing. Returns the call, when it was running.</summary>
    public Running? Cancel(long id)
    {
        if (!_running.TryGetValue(id, out var running))
        {
            return null;
        }

        running.Cancel();
        return running;
    }

    /// <summary>Cancels every read: the channel is gone, so nobody waits for one. A write runs to its end.</summary>
    public void CancelReads()
    {
        foreach (var running in _running.Values.Where(static r => !r.Write))
        {
            running.Cancel();
        }
    }

    /// <summary>
    ///     Completes once every write taken so far has run and been answered: a read waits for it, so "save, then
    ///     reload the list" shows what was saved. Already complete when no write is waiting.
    /// </summary>
    public Task WritesSoFar
    {
        get
        {
            lock (_gate)
            {
                return _writes;
            }
        }
    }

    /// <summary>
    ///     Counts <paramref name="frames" /> a POST brought against a one-second window — the socket's
    ///     <c>MaxInboundFramesPerSecond</c>, counted per batch — and says whether they fit.
    /// </summary>
    public bool TryAdmit(int frames, int maxPerSecond)
    {
        if (maxPerSecond <= 0)
        {
            return true;
        }

        lock (_gate)
        {
            var now = Environment.TickCount64;
            if (now - _windowStart >= 1000)
            {
                _windowStart = now;
                _framesInWindow = 0;
            }

            _framesInWindow += frames;
            return _framesInWindow <= maxPerSecond;
        }
    }

    /// <summary>Ends the attached connection politely, after any answer being sent.</summary>
    public async Task CloseAsync(LiveTransportClose reason, string description, CancellationToken ct)
    {
        try
        {
            await _send.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            ILiveTransport? transport;
            lock (_gate)
            {
                transport = _transport;
            }

            if (transport is { IsOpen: true })
            {
                await transport.CloseAsync(reason, description, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            ReleaseSend();
        }
    }

    /// <summary>Queues <paramref name="write" /> behind every write taken before it.</summary>
    public void AfterWrites(Func<Task> write)
    {
        lock (_gate)
        {
            _writes = Next(_writes, write);
        }

        static async Task Next(Task before, Func<Task> write)
        {
            await before.ConfigureAwait(false);
            await write().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Attaches <paramref name="transport" /> (<see cref="Attach" />) and sends it <paramref name="ready" /> first, in
    ///     one turn of the sender: an answer to a call the page's last connection made, finishing as this one opens,
    ///     goes out after the <c>ready</c>, never ahead of it.
    /// </summary>
    public async Task AttachAsync(ILiveTransport transport, int pieceChars, byte[] ready, TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            await _send.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The channel expired as the page came back: the next hello opens a new one.
            return;
        }

        try
        {
            Attach(transport, pieceChars);
            await SendOn(transport, ready, timeout, ct).ConfigureAwait(false);
        }
        finally
        {
            ReleaseSend();
        }
    }

    /// <summary>
    ///     Sends <paramref name="frame" /> on the attached connection, one frame at a time — or drops it when none is
    ///     attached: the page sends the call again when it reconnects.
    /// </summary>
    public async Task SendAsync(byte[] frame, TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            await _send.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The channel expired while this answer was on its way: nobody is left to read it.
            return;
        }

        try
        {
            ILiveTransport? transport;
            lock (_gate)
            {
                transport = _transport;
            }

            await SendOn(transport, frame, timeout, ct).ConfigureAwait(false);
        }
        finally
        {
            ReleaseSend();
        }
    }

    // The caller holds the sender.
    private static async Task SendOn(ILiveTransport? transport, byte[] frame, TimeSpan timeout, CancellationToken ct)
    {
        if (transport is not { IsOpen: true })
        {
            return;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout > TimeSpan.Zero)
        {
            deadline.CancelAfter(timeout);
        }

        try
        {
            await transport.SendAsync(frame, deadline.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or System.Net.WebSockets.WebSocketException or ObjectDisposedException)
        {
            // A page that stopped reading (SendTimeout), or a connection that died mid-send: dropped, and the page
            // sends the call again on its next connection.
            if (ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                transport.Record.Ended(ClosedBy.Timeout, "send timeout");
            }

            transport.Abort();
        }
    }

    private void ReleaseSend()
    {
        try
        {
            _send.Release();
        }
        catch (ObjectDisposedException)
        {
            // Expired while this answer was being sent: there is no next sender to let in.
        }
    }

    /// <summary>Lets go of what the channel holds, once it has expired.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _expiry?.Dispose();
            _expiry = null;
        }

        _send.Dispose();
        Inbound.Dispose();
    }

    /// <summary>A call this channel is running or holding for its turn.</summary>
    internal sealed class Running(bool write, long bytes) : IDisposable
    {
        private const int Waiting = 0;
        private const int Begun = 1;
        private const int Dropped = 2;

        private readonly CancellationTokenSource _cancel = new();
        private int _state;

        /// <summary>What the call answers, once it is known; null when it is cancelled.</summary>
        public Task<DataReply?>? Answer { get; set; }

        /// <summary>A write's key and the replay entry it owns, while it waits its turn.</summary>
        public (string Key, TaskCompletionSource<DataReply?> Owned)? Claim { get; set; }

        /// <summary>Moves a call from waiting to running; false when it was cancelled first.</summary>
        public bool Begin() => Interlocked.CompareExchange(ref _state, Begun, Waiting) == Waiting;

        /// <summary>Marks a call that has not begun as never to run; false when it already runs.</summary>
        public bool Drop() => Interlocked.CompareExchange(ref _state, Dropped, Waiting) == Waiting;

        /// <summary>Whether the call is a write.</summary>
        public bool Write { get; } = write;

        /// <summary>The bytes the call was sent in.</summary>
        public long Bytes { get; } = bytes;

        /// <summary>Trips when the page cancels the call.</summary>
        public CancellationToken Cancelled => _cancel.Token;

        public void Cancel()
        {
            try
            {
                _cancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Finished meanwhile: nothing left to cancel.
            }
        }

        public void Dispose() => _cancel.Dispose();
    }
}
