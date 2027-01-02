using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Live;

// A page that follows a singleton's event (BoardApp): the event is raised from threads that are not the
// session's, in bursts, and may land anywhere in a dispatch — while its handler runs, inside any of its renders,
// after its read. Whatever was last written is on the reader's page without another event, a component that asks
// for a render from every render is slowed and named, and the session goes on answering.
//
// Every point is chosen by the test from inside the page's own Render, and every burst has returned before that
// Render does, so nothing here depends on how fast the machine is.
[Collection("HostEnvironment")]
public sealed class FollowedSourceRenderTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task A_burst_at_every_point_of_a_dispatch_leaves_the_last_value_on_the_page_without_another_event(int lastWalk)
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board);
        board.InHandler = () => board.Burst(1);
        board.Arm(walk =>
        {
            if (walk <= lastWalk)
            {
                board.Burst(walk + 1);
            }
        });

        await page.Click("filter");
        var frame = await page.Until($"notices {lastWalk + 1}.", $"page {lastWalk + 1}.");

        Assert.Contains("row 3 from october.", frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_that_comes_back_inside_the_dispatchs_last_render_is_on_the_page_without_another_event()
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board);
        board.Hold();
        board.Arm(walk =>
        {
            if (walk < 3)
            {
                board.Burst(walk);
            }
            else
            {
                board.ReleaseFromOutside();
            }
        });

        await page.Click("filter");
        var frame = await page.Until("row 3 from october.");

        Assert.Contains("notices 2.", frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_burst_inside_a_render_is_one_more_render_however_many_threads_raised_it()
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board);
        board.Arm(walk =>
        {
            if (walk == 1)
            {
                board.Burst(7, threads: 16);
            }
        });

        await page.Click("filter");
        await page.Until("notices 7.");
        await page.Settled();

        Assert.Equal(2, board.Walks);
    }

    // The first raise finds the session idle and renders it on the thread that raised. That render is held inside
    // the header until every other thread has raised, so all of them land while it is being made.
    [Fact]
    public async Task A_burst_that_lands_while_an_idle_session_renders_is_one_more_render_however_many_threads_raised_it()
    {
        const int Threads = 16;
        var board = new PrinterBoard();
        await using var page = await Page.Open(board);
        using var theRestHaveRaised = new ManualResetEventSlim();
        var raised = 0;
        board.Arm(static _ => { }, walk =>
        {
            if (walk == 1)
            {
                theRestHaveRaised.Wait(TestContext.Current.CancellationToken);
            }
        });

        board.Burst(9, Threads, () =>
        {
            if (Interlocked.Increment(ref raised) >= Threads - 1)
            {
                theRestHaveRaised.Set();
            }
        });
        await page.Until("notices 9.", "page 9.");
        await page.Settled();

        // The render that was held, and one for everything raised while it was.
        Assert.Equal(2, board.NoticesWalks);
        Assert.InRange(board.Walks, 1, 2);
    }

    [Fact]
    public async Task A_page_that_asks_for_a_render_from_every_render_is_slowed_and_named_and_the_session_still_answers()
    {
        var board = new PrinterBoard();
        var pauses = new CountedPauses(RenderPace.Pause, () => Volatile.Read(ref board.RunawayRenders));
        await using var page = await Page.Open(board, clock: pauses);

        await page.Navigate("/board/runaway");
        var warning = await page.Said("BoardRunawayPage");
        var rendersWhenNamed = Volatile.Read(ref board.RunawayRenders);
        await Rask.TestSupport.WaitFor.True(() => pauses.Count >= Pauses, "a page that goes on asking to be paused again and again");
        var betweenPauses = pauses.Between();
        await page.Navigate("/board/list");
        var answered = await page.Until("row 3 from ever.");

        Assert.Equal(RaskLogLevel.Warning, warning.Level);
        Assert.InRange(rendersWhenNamed, 1, 64);
        Assert.All(betweenPauses, static renders => Assert.InRange(renders, 0, RendersARequestMayMake));
        Assert.Equal("/board/list", LiveFrames.HistoryUrl(answered));
    }

    [Fact]
    public async Task A_page_whose_children_read_again_for_every_render_is_slowed_and_named_and_the_session_still_answers()
    {
        var board = new PrinterBoard();
        var pauses = new CountedPauses(RenderPace.Pause, () => Volatile.Read(ref board.EchoRenders));
        await using var page = await Page.Open(board, clock: pauses);

        await page.Navigate("/board/echo");
        var warning = await page.Said(nameof(BoardEcho));
        await Rask.TestSupport.WaitFor.True(() => pauses.Count >= Pauses, "a page that goes on asking to be paused again and again");
        var betweenPauses = pauses.Between();
        await page.Navigate("/board/list");
        var answered = await page.Until("row 3 from ever.");

        Assert.Equal(RaskLogLevel.Warning, warning.Level);
        Assert.All(betweenPauses, static renders => Assert.InRange(renders, 0, RendersARequestMayMake));
        Assert.Equal("/board/list", LiveFrames.HistoryUrl(answered));
    }

    // The render a pause ends in tells no OnRendered of components drawn before, so the first pause is the loop's end.
    [Theory]
    [InlineData("/board/after-render", nameof(BoardAfterRenderPage))]
    [InlineData("/board/after-render-many", nameof(BoardAfterRender))]
    public async Task A_page_that_asks_for_a_render_after_every_render_is_named_and_its_loop_is_over(string address, string asker)
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board, clock: new PausesOverAtOnce());
        var answered = page.Until("row 3 from after.");

        // As a page in use has been: every event's render was followed by hooks that asked, and none of them was a loop.
        for (var visit = 0; visit < RenderPace.Streak * 2; visit++)
        {
            await page.Navigate("/board/after-render-once", $"n={visit}");
        }

        await page.Navigate(address);
        var warning = await page.Said(asker);
        await page.Navigate("/board/list", "from=after");
        await answered;

        Assert.Equal(RaskLogLevel.Warning, warning.Level);
    }

    // The pauses are over at once and the clock stands still, so the row is one however slow the machine is.
    [Fact]
    public async Task A_page_that_goes_on_asking_for_its_own_renders_is_left_as_it_stands_and_answers_its_reader()
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board, clock: new PausesOverAtOnce());

        // Read all along: a page whose frames nobody takes is held up by its connection, not by its pace.
        var answered = page.Until("row 3 from after.");
        await page.Navigate("/board/echo");
        await page.Said("is left as it stands");
        var renders = Volatile.Read(ref board.EchoRenders);
        await page.Navigate("/board/list", "from=after");
        await answered;

        // One may have been under way as the page was left.
        Assert.InRange(Volatile.Read(ref board.EchoRenders), renders, renders + 1);
        Assert.InRange(renders, RenderPace.Most, RenderPace.Most * 2);
    }

    // Several pushes a second for minutes, in one stroke: with the clock standing still they are all one row, if any are.
    [Fact]
    public async Task A_page_that_pushes_draw_and_that_reads_for_each_of_them_is_never_stopped()
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board, clock: new PausesOverAtOnce());
        await page.Navigate("/board/ticks");
        await page.Until("read 0.");

        for (var push = 1; push <= RenderPace.Most * 2; push++)
        {
            board.Burst(push, threads: 1);
            await page.Until($"read {push}.");
        }

        Assert.DoesNotContain(page.Heard, static e => e.Message.Contains("is left as it stands", StringComparison.Ordinal));
    }

    // The page is there before its first read is back, so a push may be read beside it: whichever ends last, the push stays.
    [Fact]
    public async Task A_read_that_comes_back_after_a_newer_ones_does_not_take_its_place()
    {
        var board = new PrinterBoard();
        var older = board.HoldTick(0);
        await using var page = await Page.Open(board);
        await page.Navigate("/board/ticks");
        await page.Until("read 0.");
        board.Burst(1, threads: 1);
        await page.Until("read 1.");

        older.SetResult();
        board.Burst(2, threads: 1);
        var frames = await page.UntilAll("read 2.");

        Assert.DoesNotContain(frames, static frame => frame.Contains("read 0.", StringComparison.Ordinal));
    }

    // A dispatch, or a render asked for, renders at most this often before it lets the session go.
    private const int RendersARequestMayMake = 3;

    // Enough of them that a row the first pause ended, and that began again, would show.
    private const int Pauses = 6;

    private sealed class PausesOverAtOnce : TimeProvider
    {
        public override long GetTimestamp() => 1;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime == RenderPace.Pause ? TimeSpan.Zero : dueTime, period);
    }

    [Fact]
    public async Task Bursts_from_many_threads_while_filters_dispatch_lose_nothing_and_throw_nothing()
    {
        var board = new PrinterBoard();
        await using var page = await Page.Open(board);
        board.Arm(static _ => { });
        using var stop = new CancellationTokenSource();
        var value = 0;
        var raisers = Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(
            () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    board.Burst(Interlocked.Increment(ref value), threads: 3);
                }
            },
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();

        for (var filter = 1; filter <= 20; filter++)
        {
            await page.Navigate("/board/list", $"from=day{filter}");
            await page.Until($"row 3 from day{filter}.");
        }

        await stop.CancelAsync();
        await Task.WhenAll(raisers);
        board.Burst(int.MaxValue);
        var last = await page.Until($"notices {int.MaxValue}.", $"page {int.MaxValue}.");

        Assert.Contains("row 3 from day20.", last, StringComparison.Ordinal);
        Assert.DoesNotContain(page.Heard, static e => e.Exception is not null || e.Level >= RaskLogLevel.Error);
    }

    private sealed class Page(
        RaskTestHost host, WebSocket ws, string html, ConcurrentQueue<RaskDiagnosticEvent> heard, IDisposable capture)
        : IAsyncDisposable
    {
        private readonly ConcurrentQueue<RaskDiagnosticEvent> _heard = heard;
        private readonly IDisposable _capture = capture;

        /// <summary>Everything the framework reported while this page was open.</summary>
        public RaskDiagnosticEvent[] Heard => [.. _heard];

        public static async Task<Page> Open(PrinterBoard board, Action<RaskServerOptions>? configure = null, TimeProvider? clock = null)
        {
            // Before the host's work starts: its requests and its socket carry this flow's capture.
            var heard = new ConcurrentQueue<RaskDiagnosticEvent>();
            var capture = RaskDiagnostics.Capture(heard.Enqueue);

            // Whole pages, so a frame says everything the reader sees.
            var host = RaskTestHost.Create<BoardApp>(
                configureServices: services => services.AddSingleton(board).AddSingleton(clock ?? TimeProvider.System),
                configureServer: configure,
                diffMode: LiveDiffMode.DisabledFull);

            // And the host's own log: what a hook reports as it comes back carries no flow, and is the host's all the same.
            Assert.True(RaskDiagnostics.UseForHost(host.Services, heard.Enqueue));
            var html = await host.Http.GetStringAsync("/board/list");
            var sessionId = MarkupAssert.SessionId(html);
            var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);

            var page = new Page(host, ws, html, heard, capture);
            await ws.SendJsonAsync(new { type = "hello", session = sessionId });
            await ws.AttachedAsync(host, sessionId);
            return page;
        }

        public Task Click(string id)
        {
            var handler = Regex.Match(
                html, $"id=\"{Regex.Escape(id)}\"[^>]*data-rask-on-click=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1));
            return ws.SendJsonAsync(new { id = handler.Groups[1].Value, type = "click" });
        }

        public Task Navigate(string path, string query = "") => ws.SendJsonAsync(new { type = "navigate", path, query });

        /// <summary>The first frame that shows every one of <paramref name="texts" />.</summary>
        public Task<string> Until(params string[] texts) =>
            ws.ReceiveUntilAsync(
                frame => texts.All(text => frame.Contains(text, StringComparison.Ordinal)),
                $"a frame that shows '{string.Join("' and '", texts)}'");

        /// <summary>Every frame up to the first that shows <paramref name="text" />, that one included.</summary>
        public async Task<List<string>> UntilAll(string text)
        {
            List<string> frames = [];
            await ws.ReceiveUntilAsync(
                frame =>
                {
                    frames.Add(frame);
                    return frame.Contains(text, StringComparison.Ordinal);
                },
                $"a frame that shows '{text}'");
            return frames;
        }

        public Task<List<string>> Settled() => ws.SettledAsync();

        /// <summary>The first report that names <paramref name="what" />.</summary>
        public async Task<RaskDiagnosticEvent> Said(string what)
        {
            try
            {
                await Rask.TestSupport.WaitFor.True(
                    () => _heard.Any(e => e.Message.Contains(what, StringComparison.Ordinal)), $"a report that names {what}");
            }
            catch (TimeoutException late)
            {
                throw new TimeoutException($"{late.Message}; reported: {string.Join(" | ", _heard.Select(static e => e.Message))}", late);
            }

            return _heard.First(e => e.Message.Contains(what, StringComparison.Ordinal));
        }

        public async ValueTask DisposeAsync()
        {
            _capture.Dispose();
            try
            {
                if (ws.State == WebSocketState.Open)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                }
            }
            catch (WebSocketException)
            {
                // The server may already have closed it.
            }

            ws.Dispose();
            host.Dispose();
        }
    }
}
