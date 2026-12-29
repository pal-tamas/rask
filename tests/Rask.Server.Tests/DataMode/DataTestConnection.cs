using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.DataMode;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.DataMode;

/// <summary>Who opens a data channel: the app's own page, or something that is not.</summary>
public enum DataCaller
{
    /// <summary>A page this host served: its origin, its page cookie, and the cookie echoed.</summary>
    OwnPage,

    /// <summary>curl: no origin, no cookie, an echo of nothing it could have read.</summary>
    Curl,

    /// <summary>The page cookie and its echo, stolen, but sent by a script on another site.</summary>
    ForeignOrigin,

    /// <summary>This origin and the cookie, but an echo that is not the cookie (another site cannot read it).</summary>
    WrongEcho,

    /// <summary>The cookie and the echo replayed by a tool that says nothing of its origin.</summary>
    NoOrigin,
}

/// <summary>A data channel opened the way a page opens one, over either transport.</summary>
internal sealed class DataTestConnection : IAsyncDisposable
{
    internal const string Proof = "test-page";
    internal const string UserHeader = "X-Test-User";
    private const string ThisOrigin = "http://localhost";

    private readonly System.Threading.Channels.Channel<string> _frames = System.Threading.Channels.Channel.CreateUnbounded<string>();
    private readonly TaskCompletionSource<string?> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _pumpCts = new();
    private readonly RaskTestHost _host;
    private readonly DataCaller _caller;
    private readonly string? _user;
    private WebSocket? _ws;
    private long _markers;
    private HttpResponseMessage? _response;
    private Task _pump = Task.CompletedTask;

    private DataTestConnection(RaskTestHost host, LiveTransportKind kind, DataCaller caller, string? user)
    {
        _host = host;
        Kind = kind;
        _caller = caller;
        _user = user;
    }

    public LiveTransportKind Kind { get; }

    /// <summary>The channel the server named in its <c>ready</c>.</summary>
    public string? Session { get; private set; }

    /// <summary>The stream's generation (HTTP only).</summary>
    public string? Generation { get; private set; }

    /// <summary>The status the HTTP stream's GET was answered with.</summary>
    public HttpStatusCode? Status { get; private set; }

    /// <summary>A host with the test user's header turned into a principal, and the probe's calls registered.</summary>
    public static RaskTestHost Host(DataProbe probe, Action<RaskServerOptions>? server = null, Task? postsLastUntil = null) =>
        RaskTestHost.Create<NoOpApp>(
            configureServices: probe.Register,
            configureMiddleware: app =>
            {
                StampUser(app);
                if (postsLastUntil is not null)
                {
                    app.Use(async (ctx, next) =>
                    {
                        await next(ctx);
                        if (HttpMethods.IsPost(ctx.Request.Method))
                        {
                            await postsLastUntil;
                        }
                    });
                }
            },
            configureServer: server);

    /// <summary>The contract the host answers.</summary>
    public static string Contract(RaskTestHost host) => host.Services.GetRequiredService<DataCalls>().Contract;

    /// <summary>
    ///     Opens a channel and returns once the server has answered the hello — with <c>ready</c>, <c>rebuild</c>, or by
    ///     ending the connection.
    /// </summary>
    public static async Task<DataTestConnection> OpenAsync(
        RaskTestHost host, LiveTransportKind kind, DataCaller caller = DataCaller.OwnPage, string? session = null,
        string? contract = null, int? limit = null, string? user = null)
    {
        var connection = new DataTestConnection(host, kind, caller, user);
        contract ??= Contract(host);
        if (kind == LiveTransportKind.WebSocket)
        {
            await connection.OpenSocketAsync(session, contract, limit);
        }
        else
        {
            await connection.OpenStreamAsync(session, contract, limit);
        }

        return connection;
    }

    /// <summary>The first frame: <c>ready</c> or <c>rebuild</c>; null when the connection ended without one.</summary>
    public async Task<JsonElement?> HelloAnswerAsync()
    {
        if (await TryNextAsync(LiveFrames.HangCeiling) is not { } frame)
        {
            return null;
        }

        using var document = JsonDocument.Parse(frame);
        var answer = document.RootElement.Clone();
        if (answer.GetProperty("type").GetString() == "ready")
        {
            Session = answer.GetProperty("session").GetString();
            if (answer.TryGetProperty("generation", out var generation))
            {
                Generation = generation.GetInt32().ToString(CultureInfo.InvariantCulture);
            }
        }

        return answer;
    }

    /// <summary>Opens, and fails the test unless the server answered <c>ready</c>.</summary>
    public static async Task<DataTestConnection> ReadyAsync(
        RaskTestHost host, LiveTransportKind kind, string? session = null, int? limit = null, string? user = null)
    {
        var connection = await OpenAsync(host, kind, session: session, limit: limit, user: user);
        var answer = await connection.HelloAnswerAsync();
        Assert.Equal("ready", answer?.GetProperty("type").GetString());
        return connection;
    }

    /// <summary>Sends one frame — over HTTP as a POST of a one-frame batch — and returns the POST's status.</summary>
    public async Task<HttpStatusCode?> SendAsync(object frame)
    {
        var json = JsonSerializer.Serialize(frame);
        if (_ws is not null)
        {
            await _ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);
            return null;
        }

        return await PostAsync("[" + json + "]");
    }

    /// <summary>Sends one frame over the socket; false when the server has ended the connection, which takes no more.</summary>
    public async Task<bool> TrySendAsync(object frame)
    {
        try
        {
            await SendAsync(frame);
            return true;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or WebSocketException or IOException)
        {
            return false;
        }
    }

    /// <summary>POSTs <paramref name="body" /> as it is, with this connection's headers.</summary>
    public async Task<HttpStatusCode> PostAsync(string body, string? session = null, string? generation = null, DataCaller? caller = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/_rask/send")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(DataChannel.ModeHeader, "data");
        request.Headers.Add(DataChannel.SessionHeader, session ?? Session ?? string.Empty);
        request.Headers.Add("Rask-Stream", generation ?? Generation ?? string.Empty);
        Stamp(request.Headers, caller ?? _caller, _user);
        using var response = await _host.Http.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>The next frame, or null when none came in time or the connection ended.</summary>
    public async Task<string?> TryNextAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            return await _frames.Reader.ReadAsync(cts.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or System.Threading.Channels.ChannelClosedException)
        {
            return null;
        }
    }

    /// <summary>The next frame; fails the test when none comes.</summary>
    public async Task<JsonElement> NextAsync()
    {
        var frame = await TryNextAsync(LiveFrames.HangCeiling);
        Assert.NotNull(frame);
        using var document = JsonDocument.Parse(frame);
        return document.RootElement.Clone();
    }

    /// <summary>
    ///     Waits until the server has taken every frame sent so far. A socket's send completes when the bytes leave,
    ///     not when the server has read them; the server takes a connection's frames in order and answers a call to
    ///     an op it does not know at once, so that answer coming back means everything before it was taken.
    /// </summary>
    /// <remarks>Only for a moment when no other reply is due: it takes the next reply to be its own.</remarks>
    public async Task TakenSoFarAsync()
    {
        var marker = ++_markers + 1_000_000;
        await SendAsync(new { type = "query", id = marker, op = "(taken so far)" });
        var reply = await ReplyAsync();

        Assert.Equal(marker, reply.GetProperty("id").GetInt64());
        Assert.True(reply.GetProperty("unknown").GetBoolean());
    }

    /// <summary>The next <c>reply</c>, put back together when it came in parts; fails the test when none comes.</summary>
    public async Task<JsonElement> ReplyAsync()
    {
        var pieces = new SortedDictionary<int, string>();
        while (true)
        {
            var frame = await NextAsync();
            var type = frame.GetProperty("type").GetString();
            if (type == "reply")
            {
                return frame;
            }

            Assert.Equal("part", type);
            pieces[frame.GetProperty("seq").GetInt32()] = frame.GetProperty("data").GetString()!;
            if (pieces.Count == frame.GetProperty("of").GetInt32())
            {
                using var whole = JsonDocument.Parse(string.Concat(pieces.Values));
                return whole.RootElement.Clone();
            }
        }
    }

    /// <summary>How the server ended the connection: its reason, or null when it did not end in time.</summary>
    public async Task<string?> ClosedAsync()
    {
        try
        {
            return await _closed.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    /// <summary>The connection dies under the page: no close handshake, no goodbye.</summary>
    public async Task DropAsync()
    {
        _ws?.Abort();
        await _pumpCts.CancelAsync();
        _response?.Dispose();
        try
        {
            await _pump;
        }
        catch
        {
            // The pump swallows its own endings.
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_ws is { State: WebSocketState.Open })
            {
                await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
            }
        }
        catch
        {
            // Already gone.
        }

        await DropAsync();
        _ws?.Dispose();
        _pumpCts.Dispose();
    }

    private static void StampUser(IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Headers.TryGetValue(UserHeader, out var name) && !string.IsNullOrEmpty(name))
            {
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, name!)], "TestCookie"));
            }

            await next(ctx);
        });

    private static void Stamp(System.Net.Http.Headers.HttpHeaders headers, DataCaller caller, string? user)
    {
        if (user is not null)
        {
            headers.TryAddWithoutValidation(UserHeader, user);
        }

        switch (caller)
        {
            case DataCaller.OwnPage:
                headers.TryAddWithoutValidation("Origin", ThisOrigin);
                headers.TryAddWithoutValidation("Cookie", "rask-page=" + Proof);
                headers.TryAddWithoutValidation("rask-page", Proof);
                break;
            case DataCaller.ForeignOrigin:
                headers.TryAddWithoutValidation("Origin", "https://evil.example");
                headers.TryAddWithoutValidation("Cookie", "rask-page=" + Proof);
                headers.TryAddWithoutValidation("rask-page", Proof);
                break;
            case DataCaller.WrongEcho:
                headers.TryAddWithoutValidation("Origin", ThisOrigin);
                headers.TryAddWithoutValidation("Cookie", "rask-page=" + Proof);
                headers.TryAddWithoutValidation("rask-page", "guessed-page");
                break;
            case DataCaller.NoOrigin:
                headers.TryAddWithoutValidation("Cookie", "rask-page=" + Proof);
                headers.TryAddWithoutValidation("rask-page", Proof);
                break;
            case DataCaller.Curl:
                break;
        }
    }

    private static string EchoOf(DataCaller caller) => caller switch
    {
        DataCaller.Curl => string.Empty,
        DataCaller.WrongEcho => "guessed-page",
        _ => Proof,
    };

    private async Task OpenSocketAsync(string? session, string contract, int? limit)
    {
        var client = _host.Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            var headers = new HttpRequestMessage().Headers;
            Stamp(headers, _caller, _user);
            foreach (var (name, values) in headers)
            {
                if (!string.Equals(name, "rask-page", StringComparison.OrdinalIgnoreCase))
                {
                    request.Headers[name] = values.ToArray();
                }
            }
        };

        _ws = await client.ConnectAsync(_host.WebSocketUri, CancellationToken.None);
        _pump = PumpSocketAsync(_ws);
        var hello = new Dictionary<string, object?>
        {
            ["type"] = "hello",
            ["mode"] = "data",
            ["proof"] = EchoOf(_caller),
            ["contract"] = contract,
        };
        if (session is not null)
        {
            hello["session"] = session;
        }

        if (limit is not null)
        {
            hello["limit"] = limit;
        }

        await SendAsync(hello);
    }

    private async Task OpenStreamAsync(string? session, string contract, int? limit)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/_rask/stream");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Headers.Add(DataChannel.ModeHeader, "data");
        request.Headers.Add(DataChannel.ContractHeader, contract);
        if (session is not null)
        {
            request.Headers.Add(DataChannel.SessionHeader, session);
        }

        if (limit is not null)
        {
            request.Headers.Add(DataChannel.LimitHeader, limit.Value.ToString(CultureInfo.InvariantCulture));
        }

        Stamp(request.Headers, _caller, _user);
        _response = await _host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Status = _response.StatusCode;
        if (_response.StatusCode != HttpStatusCode.OK)
        {
            _frames.Writer.TryComplete();
            _closed.TrySetResult(null);
            return;
        }

        _pump = PumpStreamAsync(await _response.Content.ReadAsStreamAsync());
    }

    private async Task PumpSocketAsync(WebSocket ws)
    {
        string? reason = null;
        var buffer = new byte[16 * 1024];
        var text = new StringBuilder();
        try
        {
            while (true)
            {
                var result = await ws.ReceiveAsync(buffer, _pumpCts.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    reason = ws.CloseStatusDescription;
                    // Answered as a browser answers it, so a draining host is not left waiting out its budget.
                    if (ws.State == WebSocketState.CloseReceived)
                    {
                        await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                    }

                    break;
                }

                text.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                if (result.EndOfMessage)
                {
                    _frames.Writer.TryWrite(text.ToString());
                    text.Clear();
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException)
        {
            // Aborted: an end without a reason.
        }
        finally
        {
            _frames.Writer.TryComplete();
            _closed.TrySetResult(reason);
        }
    }

    private async Task PumpStreamAsync(Stream body)
    {
        string? reason = null;
        try
        {
            using var reader = new StreamReader(body, Encoding.UTF8);
            var eventName = string.Empty;
            var data = new StringBuilder();
            while (await reader.ReadLineAsync(_pumpCts.Token) is { } line)
            {
                if (line.Length == 0)
                {
                    if (data.Length > 0)
                    {
                        if (eventName == "close")
                        {
                            reason = data.ToString();
                            break;
                        }

                        _frames.Writer.TryWrite(data.ToString());
                    }

                    eventName = string.Empty;
                    data.Clear();
                }
                else if (line.StartsWith("event: ", StringComparison.Ordinal))
                {
                    eventName = line["event: ".Length..];
                }
                else if (line.StartsWith("data: ", StringComparison.Ordinal))
                {
                    data.Append(line.AsSpan("data: ".Length));
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // Disposed, or the response ended under the reader.
        }
        finally
        {
            _frames.Writer.TryComplete();
            _closed.TrySetResult(reason);
        }
    }
}
