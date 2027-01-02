using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;
using Rask.Core.Messaging;
using Rask.Hosting.Shared;
using Rask.Server.Http;
using Rask.Server.Transport;

namespace Rask.Server.DataMode;

/// <summary>
///     The data channel: the page's calls over the live connection (a WebSocket, or the SSE+POST fallback) in
///     data mode — no render tree, only calls and their answers.
/// </summary>
/// <remarks>
///     <para>
///         Client → server: <c>call</c> (<c>id</c>, <c>op</c>, <c>args</c>, and a write's <c>key</c>), <c>query</c>
///         (a read), <c>cancel</c> (<c>id</c>). Server → client: the frames of <see cref="DataFrames" />.
///     </para>
///     <para>
///         Writes run one after another in the order they were sent; reads run at once, beside everything. Both
///         are capped like a live session's handlers (<c>MaxPendingHandlers</c>, <c>MaxPendingHandlerBytes</c>,
///         <c>HandlerTimeout</c>). A write answers once per key (<see cref="DataReplayCache" />); a call sent again
///         while it still runs is not started twice.
///     </para>
/// </remarks>
internal sealed class DataChannel(
    DataCalls calls, DataReplayCache replays, IServiceScopeFactory scopes, RaskServerLimits limits, LiveSessionStore store)
{
    /// <summary>The HTTP fallback's mark of a data-mode request: <c>Rask-Mode: data</c>.</summary>
    internal const string ModeHeader = Rask.Core.Live.DataModeWire.ModeHeader;

    /// <summary>The channel a request names.</summary>
    internal const string SessionHeader = Rask.Core.Live.DataModeWire.SessionHeader;

    /// <summary>The contract a stream's page was built against.</summary>
    internal const string ContractHeader = Rask.Core.Live.DataModeWire.ContractHeader;

    /// <summary>The largest frame a stream's page wants.</summary>
    internal const string LimitHeader = Rask.Core.Live.DataModeWire.LimitHeader;

    /// <summary>The page cookie, echoed (the same header Rask's inside endpoints read).</summary>
    internal const string ProofHeader = OwnPage.Header;

    private const string Reached = "a data call";

    private readonly ConcurrentDictionary<string, DataSession> _sessions = new(StringComparer.Ordinal);

    /// <summary>The contract this host answers.</summary>
    public string Contract => calls.Contract;

    /// <summary>How many channels this host holds, attached or waiting out their grace period.</summary>
    public int Count => _sessions.Count;

    /// <summary>Whether an HTTP request is for the data channel.</summary>
    public static bool Asks(HttpRequest request) =>
        string.Equals(request.Headers[ModeHeader].ToString(), Rask.Core.Live.DataModeWire.Mode, StringComparison.Ordinal);

    /// <summary>
    ///     Whether <paramref name="request" /> — a socket's upgrade, or a stream's GET or a POST — comes from the app's
    ///     own page (W7): a browser said where it came from and it is this origin, the page cookie came back, and
    ///     <paramref name="echoed" /> repeats it. No IP rule. A caller that says nothing of its origin (curl) is not a
    ///     page.
    /// </summary>
    public static bool IsOwnPage(HttpRequest request, string? echoed) =>
        echoed is { Length: > 0 }
        && (request.Headers.Origin.Count > 0 || request.Headers.Referer.Count > 0 || request.Headers["Sec-Fetch-Site"].Count > 0)
        && OwnPage.Allows(request, echoed);

    /// <summary>
    ///     Opens the channel <paramref name="hello" /> asks for: the one it names when it is this user's and still held,
    ///     else a new one. The connection attaches with its <c>ready</c> (<see cref="DataSession.AttachAsync" />), so no
    ///     answer goes out on it first.
    /// </summary>
    public (DataOpenStatus Status, DataSession? Session) Open(DataHello hello, HttpRequest request, ClaimsPrincipal user)
    {
        if (!IsOwnPage(request, hello.Proof))
        {
            return (DataOpenStatus.Refused, null);
        }

        if (!string.Equals(hello.Contract, Contract, StringComparison.Ordinal))
        {
            return (DataOpenStatus.Rebuild, null);
        }

        var session = hello.Session is { } named && Find(named, user) is { } held
            ? held
            : NewSession(user);
        if (session is null)
        {
            return (DataOpenStatus.Full, null);
        }

        return (DataOpenStatus.Ready, session);
    }

    /// <summary>The channel <paramref name="id" />, when it is <paramref name="user" />'s.</summary>
    public DataSession? Find(string id, ClaimsPrincipal user) =>
        _sessions.TryGetValue(id, out var session) && RaskEndpointExtensions.SameSessionUser(user, session.User)
            && RaskEndpointExtensions.SameSessionUser(session.User, user)
            ? session
            : null;

    /// <summary>
    ///     <paramref name="transport" /> ended. When it was the one attached, the channel waits out the grace period for
    ///     the page to come back, then goes, cancelling its reads.
    /// </summary>
    public void Disconnected(DataSession session, ILiveTransport transport)
    {
        if (session.Detach(transport) is { } expiry)
        {
            _ = ExpireAsync(session, expiry);
        }
    }

    /// <summary>Takes one frame the page sent: a call, a query, or a cancel.</summary>
    public DataFrameStatus Take(DataSession session, JsonElement frame, int payloadLength, CancellationToken stopping)
    {
        // A call is the channel's: the POST that brought it ends without waiting for it.
        using var outside = RequestAmbient.Leave();
        if (IdOf(frame) is not { } id || !frame.TryGetProperty("type"u8, out var type) || type.ValueKind != JsonValueKind.String)
        {
            return DataFrameStatus.Handled;
        }

        if (type.ValueEquals("cancel"u8))
        {
            Cancel(session, id);
            return DataFrameStatus.Handled;
        }

        var asQuery = type.ValueEquals("query"u8);
        if (!asQuery && !type.ValueEquals("call"u8))
        {
            return DataFrameStatus.Handled;
        }

        if (RefusedForNoKey(session, frame, id, asQuery, stopping))
        {
            return DataFrameStatus.Handled;
        }

        if (Registered(frame, asQuery) is not { } call)
        {
            _ = session.SendAsync(DataFrames.Reply(id, DataReply.NotKnown), limits.SendTimeout, stopping);
            return DataFrameStatus.Handled;
        }

        if (OverCaps(session, payloadLength))
        {
            return DataFrameStatus.Refused;
        }

        var write = call.Kind == DataCallKind.Write;
        if (session.Start(id, payloadLength, write, out var already) is not { } running)
        {
            // Sent again while it still runs: it is not started twice, and the answer goes out again once it is known
            // — the first may have gone to the connection that dropped. The page takes an answer once.
            if (already?.Answer is { } known)
            {
                _ = SendAnswerAsync(session, id, known, stopping);
            }

            return DataFrameStatus.Handled;
        }

        var args = frame.TryGetProperty("args"u8, out var argsElement) ? argsElement.Clone() : default;
        if (write)
        {
            StartWrite(session, id, running, call, args, KeyOf(frame)!, stopping);
        }
        else
        {
            StartRead(session, id, running, call, args, stopping);
        }

        return DataFrameStatus.Handled;
    }

    /// <summary>The answer to a write sent without its key.</summary>
    internal static readonly DataReply NoKey =
        new DataReply.Refused("malformed", "The change was sent without its key, so it was not made.");

    // A write with no key cannot be answered once: malformed, refused at once and never run, so the page is not left
    // waiting out its timeout.
    private bool RefusedForNoKey(DataSession session, JsonElement frame, long id, bool asQuery, CancellationToken stopping)
    {
        if (asQuery || KeyOf(frame) is not null || calls.Find(OpOf(frame) ?? string.Empty) is not { Kind: DataCallKind.Write })
        {
            return false;
        }

        store.Metrics?.FrameRejected("malformed");
        _ = session.SendAsync(DataFrames.Reply(id, NoKey), limits.SendTimeout, stopping);
        return true;
    }

    private static long? IdOf(JsonElement frame) =>
        frame.TryGetProperty("id"u8, out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value)
        && value > 0
            ? value
            : null;

    // The page's key for a write, drawn once for it (the client always sends one).
    private static string? KeyOf(JsonElement frame) =>
        frame.TryGetProperty("key"u8, out var key) && key.ValueKind == JsonValueKind.String && key.GetString() is { Length: > 0 } sent
            ? sent
            : null;

    private static string? OpOf(JsonElement frame) =>
        frame.TryGetProperty("op"u8, out var op) && op.ValueKind == JsonValueKind.String ? op.GetString() : null;

    // The call the frame names, when this host has it and the frame may ask for it (a query only reads).
    private DataCallRegistration? Registered(JsonElement frame, bool asQuery) =>
        OpOf(frame) is { } op && calls.Find(op) is { } call && !(asQuery && call.Kind == DataCallKind.Write)
            ? call
            : null;

    private bool OverCaps(DataSession session, int payloadLength) =>
        (limits.MaxPendingHandlers > 0 && session.RunningCount >= limits.MaxPendingHandlers)
        || (limits.MaxPendingHandlerBytes > 0 && session.RunningBytes + payloadLength > limits.MaxPendingHandlerBytes);

    // A write cancelled before its turn never runs, so its key is let go: sent again, it runs.
    private void Cancel(DataSession session, long id)
    {
        if (session.Cancel(id) is { Claim: { } claim } cancelled && cancelled.Drop())
        {
            replays.Forget(session.UserKey, claim.Key, claim.Owned);
        }
    }

    private void StartRead(
        DataSession session, long id, DataSession.Running running, DataCallRegistration call, JsonElement args,
        CancellationToken stopping)
    {
        _ = running.Begin();
        // After the writes the page sent before it, so "save, then reload the list" shows what was saved; beside
        // every other read.
        var writesBefore = session.WritesSoFar;
        var read = Task.Run(async () =>
        {
            await writesBefore.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return await RunAsync(call, args, session, running, stopping).ConfigureAwait(false);
        }, CancellationToken.None);
        running.Answer = read;
        _ = AnswerAsync(session, id, running, read, stopping);
    }

    private void StartWrite(
        DataSession session, long id, DataSession.Running running, DataCallRegistration call, JsonElement args, string key,
        CancellationToken stopping)
    {
        var (answer, owned) = replays.Claim(session.UserKey, key);
        running.Answer = answer;
        if (owned is null)
        {
            // Answered (or being answered) already: the same answer, and the write does not run again.
            _ = AnswerAsync(session, id, running, answer, stopping);
            return;
        }

        running.Claim = (key, owned);
        session.AfterWrites(() => WriteAsync(call, args, session, id, running, stopping));
    }

    // A new channel in a capacity slot of its own, or null when the host has none to give.
    private DataSession? NewSession(ClaimsPrincipal user)
    {
        if (!store.TryReserveSlot())
        {
            return null;
        }

        while (true)
        {
            var id = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_');
            var session = new DataSession(id, user, RaskEndpointExtensions.UserKey(user));
            if (_sessions.TryAdd(id, session))
            {
                return session;
            }

            session.Dispose();
        }
    }

    private async Task ExpireAsync(DataSession session, CancellationToken expiry)
    {
        try
        {
            await Task.Delay(limits.SessionGracePeriod, expiry).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (session.StillDetached(expiry))
        {
            Remove(session);
        }
    }

    private async Task WriteAsync(
        DataCallRegistration call, JsonElement args, DataSession session, long id, DataSession.Running running,
        CancellationToken stopping)
    {
        var (key, owned) = running.Claim!.Value;
        var reply = running.Begin()
            ? await RunAsync(call, args, session, running, stopping).ConfigureAwait(false)
            : null;
        if (reply is null)
        {
            replays.Forget(session.UserKey, key, owned);
        }
        else
        {
            owned.TrySetResult(reply);
        }

        await AnswerAsync(session, id, running, owned.Task, stopping).ConfigureAwait(false);
    }

    // Lets a channel go: its reads are cancelled, its slot handed back.
    private void Remove(DataSession session)
    {
        if (_sessions.TryRemove(new KeyValuePair<string, DataSession>(session.Id, session)))
        {
            session.CancelReads();
            session.Dispose();
            store.ReleaseSlot();
        }
    }

    // ── Drain: the host is stopping ─────────────────────────────────────────────────────────────────────────

    /// <summary>Waits for every call the channels run to finish (a write mid-save completes), or the token.</summary>
    public async Task SettleAsync(CancellationToken ct)
    {
        foreach (var session in _sessions.Values)
        {
            while (session.RunningCount > 0)
            {
                await Task.Delay(15, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Ends every channel's connection as going away: the page reconnects to whichever host comes next.</summary>
    public Task CloseAllAsync(CancellationToken ct) =>
        Task.WhenAll(_sessions.Values.Select(s => s.CloseAsync(LiveTransportClose.GoingAway, "server-shutdown", ct)));

    /// <summary>Lets every channel go, handing its slot back.</summary>
    public void RemoveAll()
    {
        foreach (var session in _sessions.Values)
        {
            Remove(session);
        }
    }

    private async Task<DataReply?> RunAsync(
        DataCallRegistration call, JsonElement args, DataSession session, DataSession.Running running, CancellationToken stopping)
    {
        if (running.Cancelled.IsCancellationRequested)
        {
            return null;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(running.Cancelled, stopping);
        if (limits.HandlerTimeout > TimeSpan.Zero)
        {
            linked.CancelAfter(limits.HandlerTimeout);
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                return await call.Handler(new DataCall(call.Op, args, session.User, scope.ServiceProvider, linked.Token))
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (running.Cancelled.IsCancellationRequested)
            {
                return null;
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                // The host stopped the call, past its drain: neither the call's answer nor a fault of the app's. It is
                // not answered, and the page sends it again to whichever host it reaches next.
                throw;
            }
            catch (OperationCanceledException ex) when (linked.IsCancellationRequested)
            {
                return new DataReply.Fault(ErrorReference.Of(new TimeoutException($"The data call '{call.Op}' ran past HandlerTimeout.", ex), Reached));
            }
            catch (Exception ex)
            {
                // A call's failure is its answer: the channel, and every other call on it, goes on.
                if (Refusal.Find(ex) is { } failures)
                {
                    ErrorReference.Record(ex, Reached);
                    return new DataReply.Refused("UnprocessableContent", Refusal.Sentence(failures));
                }

                return new DataReply.Fault(ErrorReference.Of(ex, Reached));
            }
        }
    }

    private async Task AnswerAsync(
        DataSession session, long id, DataSession.Running running, Task<DataReply?> answer, CancellationToken stopping)
    {
        try
        {
            if (!running.Cancelled.IsCancellationRequested)
            {
                await SendAnswerAsync(session, id, answer, stopping).ConfigureAwait(false);
            }
        }
        finally
        {
            session.Finish(id, running);
        }
    }

    private async Task SendAnswerAsync(DataSession session, long id, Task<DataReply?> answer, CancellationToken stopping)
    {
        try
        {
            if (await answer.ConfigureAwait(false) is not { } reply)
            {
                return;
            }

            foreach (var piece in DataFrames.Pieces(id, DataFrames.Reply(id, reply), session.PieceChars))
            {
                await session.SendAsync(piece, limits.SendTimeout, stopping).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // The host is stopping: the page sends the call again to whichever host it reaches next.
        }
    }
}
