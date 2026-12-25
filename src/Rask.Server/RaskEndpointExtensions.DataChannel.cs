using System.Net.WebSockets;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.DataMode;
using Rask.Server.Diagnostics;
using Rask.Server.Transport;

namespace Rask.Server;

// The data channel on the live endpoints: a socket whose hello says `mode:"data"`, and an HTTP stream or POST marked
// `Rask-Mode: data`. Same connections, same caps; calls and their answers instead of a render session
// (docs/architecture/live-rendering.md, "Data mode").
public static partial class RaskEndpointExtensions
{
    private static async Task RunDataSocketAsync(
        WebSocket ws, SocketReader reader, JsonElement hello, HttpRequest upgrade, ClaimsPrincipal user,
        WebSocketTransport transport, RaskServerLimits limits, CancellationToken ct)
    {
        var services = upgrade.HttpContext.RequestServices;
        var channel = services.GetRequiredService<DataChannel>();
        var stopping = services.GetRequiredService<RaskDrainCoordinator>().HardStopping;

        var opened = DataHello.Of(hello);
        var (status, session) = channel.Open(opened, upgrade, user);
        if (session is null)
        {
            await DataRefusedAsync(ws, transport, status, channel, ct).ConfigureAwait(false);
            return;
        }

        try
        {
            await session.AttachAsync(
                transport, DataFrames.PieceCharsFor(opened.Limit), DataFrames.Ready(session.Id, channel.Contract), limits.SendTimeout, ct)
                .ConfigureAwait(false);
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                if (await reader.ReceiveAsync().ConfigureAwait(false) is not { } payload)
                {
                    break;
                }

                using var frame = OpenFrame(payload, null, out _, out _);
                // A call keeps running when its connection drops — the page sends it again on the next one, and is
                // answered there — so it runs under the host's deadline, not this socket's.
                if (frame is not null
                    && channel.Take(session, frame.RootElement, payload.Length, stopping) == DataFrameStatus.Refused)
                {
                    await ClosePolicyViolationAsync(ws, transport.Record, "handler backlog").ConfigureAwait(false);
                    break;
                }
            }
        }
        finally
        {
            channel.Disconnected(session, transport);
        }
    }

    // Not the app's own page, or no room: closed as a policy violation, saying nothing more. Another contract: told
    // to rebuild.
    private static async Task DataRefusedAsync(
        WebSocket ws, WebSocketTransport transport, DataOpenStatus status, DataChannel channel, CancellationToken ct)
    {
        if (status == DataOpenStatus.Rebuild)
        {
            await transport.SendAsync(DataFrames.Rebuild(channel.Contract), ct).ConfigureAwait(false);
            transport.Record.Ended(ClosedBy.Server, "rebuild");
            await transport.CloseAsync(LiveTransportClose.Normal, "rebuild", ct).ConfigureAwait(false);
            return;
        }

        await ClosePolicyViolationAsync(ws, transport.Record, ReasonOf(status)).ConfigureAwait(false);
    }

    // Why a hello got no channel, as the close says it: not the page, or no room (at MaxSessions, or draining).
    private static string ReasonOf(DataOpenStatus status) => status == DataOpenStatus.Full ? "capacity" : "proof";

    // A stream that got no channel: told to rebuild, or closed with why.
    private static async Task StreamRefusedAsync(SseTransport transport, DataOpenStatus status, DataChannel channel, CancellationToken ct)
    {
        if (status == DataOpenStatus.Rebuild)
        {
            await transport.SendAsync(DataFrames.Rebuild(channel.Contract), ct).ConfigureAwait(false);
        }

        await transport.CloseAsync(
            status == DataOpenStatus.Rebuild ? LiveTransportClose.Normal : LiveTransportClose.PolicyViolation,
            status == DataOpenStatus.Rebuild ? "rebuild" : ReasonOf(status), ct).ConfigureAwait(false);
    }

    /// <summary>A data channel's stream: <c>ready</c> (or <c>rebuild</c>) first, then the answers.</summary>
    private static async Task StreamDataAsync(HttpContext ctx)
    {
        if (!IsSameOrigin(ctx.Request) || IsCrossSiteFetch(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var hello = DataHello.Of(ctx.Request);
        // The same answer as Rask's inside endpoints give anyone but the app's own page.
        if (!DataChannel.IsOwnPage(ctx.Request, hello.Proof))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var channel = ctx.RequestServices.GetRequiredService<DataChannel>();
        var limits = ctx.RequestServices.GetRequiredService<RaskServerLimits>();
        var registry = ctx.RequestServices.GetRequiredService<StreamRegistry>();
        var drain = ctx.RequestServices.GetRequiredService<RaskDrainCoordinator>();

        using var scope = drain.TrackSocket();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, drain.HardStopping);
        var ct = linked.Token;

        await OpenEventStreamAsync(ctx.Response, ct).ConfigureAwait(false);
        var generation = registry.NextGeneration();
        var transport = new SseTransport(ctx.Response.BodyWriter, generation, lifetime: ct);

        var (status, session) = channel.Open(hello, ctx.Request, UserOf(ctx));
        if (session is null)
        {
            await StreamRefusedAsync(transport, status, channel, ct).ConfigureAwait(false);
            return;
        }

        try
        {
            await session.AttachAsync(
                transport,
                DataFrames.PieceCharsFor(hello.Limit),
                DataFrames.Ready(session.Id, channel.Contract, generation, limits.MaxInboundFrameBytes),
                limits.SendTimeout,
                ct).ConfigureAwait(false);
            await KeepAliveAsync(transport, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The page went away, the drain's deadline passed, or the page's next stream took over.
        }
        finally
        {
            channel.Disconnected(session, transport);
            transport.Abort();
            await transport.WaitForWritesAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
    }

    /// <summary>A data channel's frames, as a POST of a JSON array, for the stream it names.</summary>
    private static async Task SendDataAsync(HttpContext ctx)
    {
        if (!IsSameOrigin(ctx.Request) || IsCrossSiteFetch(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var channel = ctx.RequestServices.GetRequiredService<DataChannel>();
        var named = ctx.Request.Headers[DataChannel.SessionHeader].ToString();
        // One answer for "not the page", "no such channel" and "not yours", so none can be probed for.
        if (!DataChannel.IsOwnPage(ctx.Request, ctx.Request.Headers[DataChannel.ProofHeader].ToString())
            || named.Length == 0
            || channel.Find(named, UserOf(ctx)) is not { } session)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // A POST from a stream the page has since replaced speaks for nothing.
        if (session.Stream(ctx.Request.Headers["Rask-Stream"].ToString()) is not { } stream)
        {
            ctx.Response.StatusCode = StatusCodes.Status409Conflict;
            return;
        }

        var limits = ctx.RequestServices.GetRequiredService<RaskServerLimits>();
        var stopping = ctx.RequestServices.GetRequiredService<RaskDrainCoordinator>().HardStopping;
        var metrics = ctx.RequestServices.GetRequiredService<LiveSessionStore>().Metrics;

        await session.Inbound.WaitAsync(ctx.RequestAborted).ConfigureAwait(false);
        try
        {
            await TakeDataBatchAsync(ctx, channel, session, stream, limits, metrics, stopping).ConfigureAwait(false);
        }
        finally
        {
            session.Inbound.Release();
        }
    }

    private static async Task TakeDataBatchAsync(
        HttpContext ctx, DataChannel channel, DataSession session, SseTransport stream, RaskServerLimits limits,
        RaskMetrics? metrics, CancellationToken stopping)
    {
        using var body = await ReadBodyAsync(ctx, limits, metrics).ConfigureAwait(false);
        if (body is null)
        {
            return;
        }

        using var batch = ParseBatch(ctx, body);
        if (batch is null)
        {
            return;
        }

        if (batch.RootElement.ValueKind != JsonValueKind.Array)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var count = batch.RootElement.GetArrayLength();
        // The socket's frame-rate cap, counted per batch: a flood ends the stream as it ends a socket.
        if (!session.TryAdmit(count, limits.MaxInboundFramesPerSecond))
        {
            metrics?.FrameRejected("rate");
            _ = stream.CloseAsync(LiveTransportClose.PolicyViolation, "frame rate", CancellationToken.None);
            ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return;
        }

        var perFrame = (int)Math.Max(1, body.Length / Math.Max(1, count));
        foreach (var frame in batch.RootElement.EnumerateArray())
        {
            if (frame.ValueKind == JsonValueKind.Object
                && channel.Take(session, frame, perFrame, stopping) == DataFrameStatus.Refused)
            {
                // A cap tripped: the stream ends, the page reconnects and sends its calls again.
                metrics?.FrameRejected("backlog");
                _ = stream.CloseAsync(LiveTransportClose.PolicyViolation, "handler backlog", CancellationToken.None);
                ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                return;
            }
        }

        ctx.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
