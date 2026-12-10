using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;
using Rask.Core.Messaging;
using Rask.Hosting.Shared;
using Rask.Server.Transport;

namespace Rask.Server.DataMode;

/// <summary>What a data-mode hello asks for.</summary>
/// <param name="Session">The channel to come back to, when the page had one.</param>
/// <param name="Proof">The page cookie, echoed: the antiforgery half of the own-page proof.</param>
/// <param name="Contract">The contract the page was built against.</param>
/// <param name="Limit">The largest frame the page wants, in bytes; null for the server's choice.</param>
internal readonly record struct DataHello(string? Session, string? Proof, string? Contract, long? Limit)
{
    /// <summary>Whether a socket's hello asks for the data channel.</summary>
    public static bool Asks(JsonElement hello) =>
        hello.TryGetProperty("mode"u8, out var mode) && mode.ValueKind == JsonValueKind.String && mode.ValueEquals("data"u8);

    /// <summary>A socket's hello: <c>{"type":"hello","mode":"data","session","proof","contract","limit"}</c>.</summary>
    public static DataHello Of(JsonElement hello) =>
        new(Text(hello, "session"), Text(hello, "proof"), Text(hello, "contract"), Number(hello, "limit"));

    /// <summary>An HTTP stream's hello, as its headers say it.</summary>
    public static DataHello Of(HttpRequest request) =>
        new(Header(request, DataChannel.SessionHeader), request.Headers[DataChannel.ProofHeader].ToString(),
            Header(request, DataChannel.ContractHeader),
            long.TryParse(request.Headers[DataChannel.LimitHeader].ToString(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var limit) ? limit : null);

    private static string? Header(HttpRequest request, string name) =>
        request.Headers[name].ToString() is { Length: > 0 } value ? value : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) ? n : null;
}

/// <summary>What opening a channel came to.</summary>
internal enum DataOpenStatus
{
    /// <summary>The channel is attached; answer <c>ready</c>.</summary>
    Ready,

    /// <summary>Not the app's own page (W7): refused, with nothing said about why.</summary>
    Refused,

    /// <summary>The page was built against another contract: answer <c>rebuild</c> and run nothing.</summary>
    Rebuild,
}

/// <summary>What one frame on a data channel came to.</summary>
internal enum DataFrameStatus
{
    /// <summary>Taken (or ignored). Keep reading.</summary>
    Handled,

    /// <summary>A cap tripped: the connection ends, and the page reconnects and sends its calls again.</summary>
    Refused,
}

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
    DataCalls calls, DataReplayCache replays, IServiceScopeFactory scopes, RaskServerLimits limits)
{
    /// <summary>The HTTP fallback's mark of a data-mode request: <c>Rask-Mode: data</c>.</summary>
    internal const string ModeHeader = "Rask-Mode";

    /// <summary>The channel a request names.</summary>
    internal const string SessionHeader = "Rask-Session";

    /// <summary>The contract a stream's page was built against.</summary>
    internal const string ContractHeader = "Rask-Contract";

    /// <summary>The largest frame a stream's page wants.</summary>
    internal const string LimitHeader = "Rask-Limit";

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
        string.Equals(request.Headers[ModeHeader].ToString(), "data", StringComparison.Ordinal);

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
    ///     Opens the channel <paramref name="hello" /> asks for on <paramref name="transport" />: the one it names when
    ///     it is this user's and still held, else a new one.
    /// </summary>
    public (DataOpenStatus Status, DataSession? Session) Open(
        DataHello hello, HttpRequest request, ClaimsPrincipal user, ILiveTransport transport)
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
        session.Attach(transport, DataFrames.PieceCharsFor(hello.Limit));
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
            StartWrite(session, id, running, call, args, KeyOf(frame, session, id), stopping);
        }
        else
        {
            StartRead(session, id, running, call, args, stopping);
        }

        return DataFrameStatus.Handled;
    }

    private static long? IdOf(JsonElement frame) =>
        frame.TryGetProperty("id"u8, out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value)
        && value > 0
            ? value
            : null;

    // The page's key for a write; a page that sent none gets one only this channel and call can repeat.
    private static string KeyOf(JsonElement frame, DataSession session, long id) =>
        frame.TryGetProperty("key"u8, out var key) && key.ValueKind == JsonValueKind.String && key.GetString() is { Length: > 0 } sent
            ? sent
            : session.Id + ":" + id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The call the frame names, when this host has it and the frame may ask for it (a query only reads).
    private DataCallRegistration? Registered(JsonElement frame, bool asQuery)
    {
        if (!frame.TryGetProperty("op"u8, out var op) || op.ValueKind != JsonValueKind.String
            || calls.Find(op.GetString()!) is not { } call)
        {
            return null;
        }

        return asQuery && call.Kind == DataCallKind.Write ? null : call;
    }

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
        var read = Task.Run(() => RunAsync(call, args, session, running, stopping), CancellationToken.None);
        running.Answer = read;
        _ = AnswerAsync(session, id, running, read, stopping);
    }

    private void StartWrite(
        DataSession session, long id, DataSession.Running running, DataCallRegistration call, JsonElement args, string key,
        CancellationToken stopping)
    {
        var answer = replays.Claim(session.UserKey, key, out var owned);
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

    private DataSession NewSession(ClaimsPrincipal user)
    {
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

        if (session.StillDetached(expiry) && _sessions.TryRemove(new KeyValuePair<string, DataSession>(session.Id, session)))
        {
            session.CancelReads();
            session.Dispose();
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

    // Null when the call was cancelled: a cancelled call is answered with nothing.
    private async Task<DataReply?> RunAsync(
        DataCallRegistration call, JsonElement args, DataSession session, DataSession.Running running, CancellationToken stopping)
    {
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
            catch (OperationCanceledException ex) when (linked.IsCancellationRequested && !stopping.IsCancellationRequested)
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
