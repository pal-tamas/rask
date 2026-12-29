using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Live;

// A handler past its budget is repainted while it works. What it changes between two awaits is one change to its reader:
// a repaint waits for that stretch, and one that blocks the page on its own continuation is named, not left hanging.
[Collection("HostEnvironment")]
public sealed class PageTurnSessionTests
{
    [Fact]
    public async Task A_repaint_never_shows_what_a_handler_is_halfway_through_changing()
    {
        var board = new TurnBoard();
        await using var page = await Page.Open(board);

        await page.Click("both");
        await page.Until("asked working.");
        board.GoOn();
        await page.Until("left 1 right 1.");

        Assert.Equal(0, board.Torn);
    }

    [Fact]
    public async Task A_handler_that_blocks_on_its_own_continuation_is_named_and_its_page_goes_on()
    {
        await using var page = await Page.Open(new TurnBoard());

        await page.Click("block");
        await page.Until("asked answered.");

        var said = Assert.Single(page.Heard, static e => e.Message.Contains("without awaiting", StringComparison.Ordinal));
        Assert.Equal(RaskLogLevel.Error, said.Level);
        Assert.Contains(nameof(TurnApp), said.Message, StringComparison.Ordinal);
    }

    private sealed class Page(RaskTestHost host, WebSocket ws, string html, ConcurrentQueue<RaskDiagnosticEvent> heard, IDisposable capture) : IAsyncDisposable
    {
        public RaskDiagnosticEvent[] Heard => [.. heard];

        public static async Task<Page> Open(TurnBoard board)
        {
            // Before the host's work starts: its requests and its socket carry this flow's capture.
            var heard = new ConcurrentQueue<RaskDiagnosticEvent>();
            var capture = RaskDiagnostics.Capture(heard.Enqueue);
            var host = RaskTestHost.Create<TurnApp>(
                configureServices: services => services.AddSingleton(board), diffMode: LiveDiffMode.DisabledFull);

            // The host's own log as well: a stretch of a handler may come back in a flow that carries no capture.
            Assert.True(RaskDiagnostics.UseForHost(host.Services, heard.Enqueue));
            var html = await host.Http.GetStringAsync("/");
            var session = MarkupAssert.SessionId(html);
            var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
            await ws.SendJsonAsync(new { type = "hello", session });
            await ws.AttachedAsync(host, session);
            return new Page(host, ws, html, heard, capture);
        }

        public Task Click(string id)
        {
            var handler = Regex.Match(
                html, $"id=\"{Regex.Escape(id)}\"[^>]*data-rask-on-click=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1));
            return ws.SendJsonAsync(new { id = handler.Groups[1].Value, type = "click" });
        }

        public Task<string> Until(string text) =>
            ws.ReceiveUntilAsync(frame => frame.Contains(text, StringComparison.Ordinal), $"a frame that shows '{text}'");

        public ValueTask DisposeAsync()
        {
            capture.Dispose();
            ws.Dispose();
            host.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
