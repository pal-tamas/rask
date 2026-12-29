using System.Collections.Concurrent;
using System.Globalization;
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

    // The handler has the turn and navigates; the repaint had the navigator and waited for the turn. Both stood still for two
    // seconds, and the repaint that then went on without its turn drew the toast on the page the reader was leaving.
    [Fact]
    public async Task A_handler_that_navigates_beside_a_repaint_waits_for_nothing_and_its_toast_is_on_the_page_it_goes_to()
    {
        var board = new TurnBoard();
        await using var page = await Page.Open(board);
        await page.Click("leave");
        await page.Until("asked working.");

        board.GoOn();
        var there = await page.At("/there");

        Assert.Contains("Period closed.", there, StringComparison.Ordinal);
        Assert.DoesNotContain(page.Heard, static e => e.Message.Contains("without its turn", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_toast_drawn_while_its_handler_awaits_goes_with_the_reader_to_the_page_the_handler_sends_them_to()
    {
        var board = new TurnBoard();
        await using var page = await Page.Open(board);
        await page.Click("tell");
        await page.Until("Period closed.");

        board.GoOn();
        var there = await page.At("/there");
        await page.Follow("/elsewhere");
        var elsewhere = await page.At("/elsewhere");

        Assert.Contains("Period closed.", there, StringComparison.Ordinal);
        Assert.DoesNotContain("Period closed.", elsewhere, StringComparison.Ordinal);
    }

    // No repaint shows the page beside a stretch that never gives it a turn; what the stretch left is shown as it awaits.
    [Fact]
    public async Task A_long_handler_shows_saving_once_its_long_stretch_ends_and_each_of_its_steps_as_it_awaits()
    {
        var board = new TurnBoard();
        await using var page = await Page.Open(board, patience: TimeSpan.FromMilliseconds(50));
        await page.Click("long");
        await WaitFor.True(
            () => page.Heard.Any(static e => e.Message.Contains("without its turn", StringComparison.Ordinal)), "the repaint to give up");

        board.EndStretch();
        await page.Until("asked saving.");
        board.GoOn();
        for (var step = 1; step <= 3; step++)
        {
            await page.Until($"asked step {step}.");
            board.EndStep(step);
        }

        await page.Until("asked saved.");
    }

    // The render is asked for on the service's thread, inside the service's lock, which the page's own code is waiting for with
    // the turn: made there, it waited for that code.
    [Fact]
    public async Task A_service_that_tells_its_pages_inside_its_lock_is_not_held_by_a_page_that_reads_it()
    {
        var feed = new LockedFeed();
        var heard = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(heard.Enqueue);
        using var host = RaskTestHost.Create<LockedFeedApp>(
            configureServices: services => services.AddSingleton(feed),

            // The page's mount waits for the test: its first response is not to wait for it.
            configureServer: static options => options.QuiescenceTimeout = TimeSpan.FromMilliseconds(50),
            diffMode: LiveDiffMode.DisabledFull);
        Assert.True(RaskDiagnostics.UseForHost(host.Services, heard.Enqueue));
        var session = MarkupAssert.SessionId(await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken));
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, session);

        await Task.Factory.StartNew(
            feed.RaiseWhileThePageReads, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await ws.ReceiveUntilAsync(static frame => frame.Contains("read 7.", StringComparison.Ordinal), "a frame that shows what was read");

        Assert.DoesNotContain(heard, static e => e.Message.Contains("without its turn", StringComparison.Ordinal));
    }

    // Eszaf lost the toast in 26 of 48 of these (2026-12-29): with the budget an app has, on a host that has answered nothing.
    [Fact]
    public async Task The_first_press_on_a_cold_host_outlasts_its_budget_and_its_toast_is_on_the_page_it_goes_to()
    {
        var presses = int.Parse(Environment.GetEnvironmentVariable("RASK_TURN_COLD") ?? "4", CultureInfo.InvariantCulture);
        var (lost, withoutTurn) = (0, 0);
        for (var press = 0; press < presses; press++)
        {
            await using var page = await Page.Open(new TurnBoard());

            await page.Click("cold");
            var there = await page.At("/there");

            lost += there.Contains("Period closed.", StringComparison.Ordinal) ? 0 : 1;
            withoutTurn += page.Heard.Count(static e => e.Message.Contains("without its turn", StringComparison.Ordinal));
        }

        Assert.Equal("lost 0, without its turn 0", $"lost {lost}, without its turn {withoutTurn}");
    }

    [Fact]
    public async Task Rounds_of_saves_with_their_toasts_and_renders_beside_them_never_wait_for_one_another_and_lose_no_toast()
    {
        var rounds = int.Parse(Environment.GetEnvironmentVariable("RASK_TURN_ROUNDS") ?? "200", CultureInfo.InvariantCulture);
        var board = new TurnBoard();
        await using var page = await Page.Open(board, budget: TimeSpan.FromTicks(1));
        using var stop = new CancellationTokenSource();
        var beside = page.RenderWithoutEnd(stop.Token);
        var lost = 0;

        for (var round = 1; round <= rounds; round++)
        {
            await page.Click("round");
            var list = await page.At($"/list/{round}");
            lost += list.Contains($"Round {round} saved.", StringComparison.Ordinal) ? 0 : 1;
        }

        await stop.CancelAsync();
        await beside;
        var withoutTurn = page.Heard.Count(static e => e.Message.Contains("without its turn", StringComparison.Ordinal));
        Assert.Equal("lost 0, without its turn 0, half drawn 0", $"lost {lost}, without its turn {withoutTurn}, half drawn {board.Torn}");
    }

    private sealed class Page(RaskTestHost host, WebSocket ws, string html, ConcurrentQueue<RaskDiagnosticEvent> heard, IDisposable capture) : IAsyncDisposable
    {
        public RaskDiagnosticEvent[] Heard => [.. heard];

        // The frame that took the reader there: what they see of it first.
        public Task<string> At(string url) => ws.ReceiveNavigationToAsync(url);

        public Task Follow(string path) => ws.SendJsonAsync(new { type = "navigate", path, query = "" });

        // As a followed source would, from a thread of its own, for as long as the test runs.
        public Task RenderWithoutEnd(CancellationToken stop)
        {
            var session = host.Store.Peek(MarkupAssert.SessionId(html))!;
            return Task.Run(
                async () =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        await session.RequestRender();
                        await Task.Yield();
                    }
                },
                CancellationToken.None);
        }

        public static async Task<Page> Open(TurnBoard board, TimeSpan? patience = null, TimeSpan? budget = null)
        {
            // Before the host's work starts: its requests and its socket carry this flow's capture.
            var heard = new ConcurrentQueue<RaskDiagnosticEvent>();
            var capture = RaskDiagnostics.Capture(heard.Enqueue);
            var host = RaskTestHost.Create<TurnApp>(
                configureServices: services => services.AddSingleton(board),
                configureServer: options =>
                {
                    options.HandlerQuiescenceTimeout = budget ?? options.HandlerQuiescenceTimeout;
                    options.MaxInboundFramesPerSecond = 0;
                },
                diffMode: LiveDiffMode.DisabledFull);

            // The host's own log as well: a stretch of a handler may come back in a flow that carries no capture.
            Assert.True(RaskDiagnostics.UseForHost(host.Services, heard.Enqueue));
            var html = await host.Http.GetStringAsync("/");
            var session = MarkupAssert.SessionId(html);
            var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
            await ws.SendJsonAsync(new { type = "hello", session });
            await ws.AttachedAsync(host, session);
            if (patience is { } wait && ((IRenderHandle)host.Store.Peek(session)!).Turn is { } turn)
            {
                turn.Patience = wait;
            }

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
