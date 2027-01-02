using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A save's toast while the one before it is still up, beside it in the stack, and the earlier one closing as that save is
///     answered takes only itself down.
/// </summary>
/// <remarks>
///     <para>
///         Reported from an app whose every save says so: the first toast's countdown ended — the runtime pressed its
///         close — in the moment the next save was answered, and the toast that save had just raised went with it.
///         The press was read from the page before the answer, and one close drawn for every toast showing was found
///         again on the page after it, where it closed them all. Each toast is a component of its own now, keyed by
///         the toast, so a press reaches its own toast or nothing.
///     </para>
///     <para>
///         The moment is staged between the browser and the host: the host's answer to the second save is held, the
///         first toast's close is pressed on the page as it was, and only once the host has acked that press is the
///         answer let through. Each step waits on the protocol's acks, never on time: holding began between the first
///         save's answer and its ack, and the page sent nothing more while it waited for that ack.
///     </para>
/// </remarks>
public sealed class ToastsStackTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "[data-slot=toast]";
    private const string Standing = "[data-slot=toast]:not([data-ending-style])";

    // A network that refuses the socket: it fails as it opens, and the page goes on over HTTP.
    private const string NoSocket =
        """
        window.WebSocket = class extends EventTarget {
            constructor() {
                super();
                this.readyState = 0;
                setTimeout(() => {
                    this.readyState = 3;
                    for (const type of ['error', 'close']) { const e = new Event(type); this['on' + type]?.(e); this.dispatchEvent(e); }
                }, 0);
            }
            send() {}
            close() {}
        };
        """;

    [Fact]
    public async Task A_stacked_toast_closing_as_the_next_save_is_answered_takes_only_itself_down_and_the_stack_keeps_every_toast()
    {
        await using var staged = await StagedAsync<SaysSavedPage>();
        var page = staged.Session.Page;

        await staged.Session.StepAsync("a stacked toast closing as the next save is answered takes only itself down", () => staged.CloseFirstAsTheSecondIsAnsweredAsync());

        await staged.Session.StepAsync("the stack keeps every toast raised", async () =>
        {
            for (var i = 3; i <= 6; i++)
            {
                await page.ClickAsync("#save");
                await Expect(page.Locator(Dialog)).ToHaveCountAsync(i - 1);
            }

            var stacked = await page.Locator(Dialog).AllTextContentsAsync();
            // The newest first, as shadcn's Toaster puts them in the page: which is also what Tab and a screen reader meet first.
            Assert.Equal(["Saved 6.", "Saved 5.", "Saved 4.", "Saved 3.", "Saved 2."], stacked.Select(text => text.Trim()));
        });
    }

    // Every way the first toast goes, made on the page as it was before the second save's answer: the runtime's countdown pressing the close,
    // the cross, Escape on the toast, a swipe, the toast's own action, and one of them twice. Each takes only that toast, and none
    // of them says "This changed meanwhile.", over the socket and over plain HTTP alike.
    [Theory]
    [InlineData("countdown")]
    [InlineData("cross")]
    [InlineData("escape")]
    [InlineData("swipe")]
    [InlineData("action")]
    [InlineData("action twice")]
    [InlineData("action after the close")]
    [InlineData("countdown twice")]
    public async Task Whatever_closes_a_toast_before_the_page_has_answered_takes_only_that_toast_and_says_nothing(string way)
    {
        await using var staged = way.StartsWith("action", StringComparison.Ordinal) ? await StagedAsync<SaysSavedWithUndoPage>() : await StagedAsync<SaysSavedPage>();
        var page = staged.Session.Page;

        await staged.Session.StepAsync(way, () => staged.CloseFirstAsTheSecondIsAnsweredAsync(way));

        await ExpectLeftAsync(page, way);
    }

    // The same over a network that refuses the socket: what the page sends waits, and goes up after the presses.
    [Theory]
    [InlineData("countdown")]
    [InlineData("cross")]
    [InlineData("escape")]
    [InlineData("swipe")]
    [InlineData("action")]
    [InlineData("action twice")]
    [InlineData("action after the close")]
    [InlineData("countdown twice")]
    public async Task Whatever_closes_a_toast_before_the_page_has_answered_takes_only_that_toast_over_plain_HTTP_too(string way)
    {
        var sends = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<IPage, Task> beforeLoad = async opened =>
        {
            await opened.AddInitScriptAsync(NoSocket);
            await opened.RouteAsync("**/_rask/send", async route =>
            {
                await sends.Task;
                await route.ContinueAsync();
            });
        };
        await using var session = way.StartsWith("action", StringComparison.Ordinal)
            ? await HookSession.OpenAsync<SaysSavedWithUndoPage>(playwright, beforeLoad: beforeLoad, journey: nameof(ToastsStackTests) + ".Http")
            : await HookSession.OpenAsync<SaysSavedPage>(playwright, beforeLoad: beforeLoad, journey: nameof(ToastsStackTests) + ".Http");
        await session.HooksLoadedAsync();
        var page = session.Page;
        sends.SetResult();
        await page.ClickAsync("#save");
        await Expect(page.Locator(Dialog)).ToContainTextAsync("Saved 1.");

        await session.StepAsync(way, async () =>
        {
            sends = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await page.ClickAsync("#save");
            await CloseAsync(page, way);
            sends.SetResult();
        });

        await ExpectLeftAsync(page, way);
    }

    // What stands when the answers have come. A close says nothing. The toast's action, pressed once, runs the app's handler once; pressed
    // again, or after its toast has gone, it runs nothing and the reader is told, as any press on what has changed is: an "Undo" that
    // did not run is never silent.
    private static async Task ExpectLeftAsync(IPage page, string way)
    {
        var told = way is "action twice" or "action after the close";
        // The one that went is leaving (data-ending-style) for the length of its animation; and "Saved 2." stands first: a count of one
        // before it has come is the first toast, still there.
        await Expect(page.Locator(Standing, new() { HasTextString = "Saved 2." })).ToHaveCountAsync(1);
        await Expect(page.Locator(Standing)).ToHaveCountAsync(told ? 2 : 1);
        await page.WaitForRask();
        var says = (await page.Locator("body").InnerTextAsync()).Contains("changed meanwhile", StringComparison.Ordinal);
        Assert.Equal(told, says);
        if (way.StartsWith("action", StringComparison.Ordinal))
        {
            await Expect(page.Locator("#undone")).ToHaveTextAsync(way == "action after the close" ? "undone=0" : "undone=1");
        }
    }

    // The first toast goes the way said, on the page as it is.
    private static async Task CloseAsync(IPage page, string way)
    {
        var first = page.Locator(Dialog).First;
        var close = first.Locator("[data-rask-dismiss]");
        switch (way)
        {
            case "countdown" or "countdown twice":
                await close.EvaluateAsync("close => close.click()");
                if (way.EndsWith("twice", StringComparison.Ordinal))
                {
                    await close.EvaluateAsync("close => close.click()");
                }

                break;
            case "cross":
                await first.HoverAsync();
                await close.ClickAsync(new() { Force = true });
                break;
            case "escape":
                await page.Keyboard.PressAsync("F6");
                await page.Keyboard.PressAsync("Tab");
                await page.Keyboard.PressAsync("Escape");
                break;
            case "swipe":
                var box = (await first.BoundingBoxAsync())!;
                await page.Mouse.MoveAsync(box.X + 40, box.Y + 12);
                await page.Mouse.DownAsync();
                await page.Mouse.MoveAsync(box.X + 40, box.Y + 12);
                await page.Mouse.MoveAsync(box.X + 40 + 300, box.Y + 12, new() { Steps = 8 });
                await page.Mouse.UpAsync();
                break;
            case "action":
                await first.Locator("[data-slot=toast-action]").ClickAsync();
                break;
            case "action twice":
                // Two quick presses: the app's handler runs once, and the second, which also closes, is refused without a word.
                await first.Locator("[data-slot=toast-action]").EvaluateAsync("action => { action.click(); action.click(); }");
                break;
            case "action after the close":
                // The toast has gone from the host by the time the press is read there: its action runs nothing.
                await first.Locator("[data-rask-dismiss]").EvaluateAsync("close => close.click()");
                await first.Locator("[data-slot=toast-action]").EvaluateAsync("action => action.click()");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(way), way, null);
        }
    }

    private async Task<Staged> StagedAsync<TPage>() where TPage : Component
    {
        Gate? gate = null;
        var session = await HookSession.OpenAsync<TPage>(
            playwright,
            beforeLoad: async opened => gate = await Gate.OverAsync(opened),
            journey: nameof(ToastsStackTests) + "." + typeof(TPage).Name);
        await session.HooksLoadedAsync();
        return new Staged(session, gate!);
    }

    private sealed record Staged(HookSession Session, Gate Held) : IAsyncDisposable
    {
        // The first toast's close is pressed on the page as it was before the second save's answer, and only once the
        // host has acked that press is the answer let through: the second toast is the one left.
        public Task CloseFirstAsTheSecondIsAnsweredAsync() => CloseFirstAsTheSecondIsAnsweredAsync("countdown");

        public async Task CloseFirstAsTheSecondIsAnsweredAsync(string way)
        {
            var page = Session.Page;
            await page.ClickAsync("#save");
            await Expect(page.Locator(Dialog)).ToContainTextAsync("Saved 1.");
            await Held.SettledAsync();

            Held.Holding = true;
            await page.ClickAsync("#save");
            var save = await Held.AnsweredAsync();
            await CloseAsync(page, way);
            await Held.AnsweredAsync(after: save);
            Held.Release();

            // A press that runs nothing is told, beside the toast that stays: what stands is the theory's to say.
            if (way is not ("action twice" or "action after the close"))
            {
                await Expect(page.Locator(Dialog)).ToHaveCountAsync(1);
                await Expect(page.Locator(Dialog)).ToContainTextAsync("Saved 2.");
            }
        }

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    // Between the browser and the host: while holding, what the host sends waits here, so a press can be made on the page
    // as it was before the host's answer — exactly what a countdown ending in that gap does. Every step waits on the
    // protocol's own signals: each event the page sends carries a seq, and the host acks it once it has been run and
    // its answer sent ahead of the ack.
    private sealed class Gate
    {
        private readonly List<IWebSocketFrame> _held = [];
        private readonly Lock _lock = new();
        private IWebSocketRoute? _browser;
        private long _sent;
        private long _passed;
        private long _heldAck;
        private TaskCompletionSource _moved = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Holding { get; set; }

        public static async Task<Gate> OverAsync(IPage page)
        {
            var gate = new Gate();
            await page.RouteWebSocketAsync(new Regex("/rask/ws"), browser =>
            {
                gate._browser = browser;
                var host = browser.ConnectToServer();
                host.OnMessage(frame =>
                {
                    var ack = AckOf(frame.Text);
                    lock (gate._lock)
                    {
                        if (gate.Holding)
                        {
                            gate._held.Add(frame);
                            gate._heldAck = Math.Max(gate._heldAck, ack);
                            gate.Moved();
                            return;
                        }

                        gate._passed = Math.Max(gate._passed, ack);
                        gate.Moved();
                    }

                    Pass(browser, frame);
                });
                browser.OnMessage(frame =>
                {
                    var seq = SeqOf(frame.Text);
                    lock (gate._lock)
                    {
                        gate._sent = Math.Max(gate._sent, seq);
                        gate.Moved();
                    }

                    Pass(host, frame);
                });
            });
            return gate;
        }

        // Every event the page has sent is acked, and the acks have reached the page.
        public Task SettledAsync() => UntilAsync(() => _sent > 0 && _passed == _sent);

        // The page has sent an event after <paramref name="after" />, and the host's ack of it — with the answer ahead of
        // it — is held here. Returns that event's seq.
        public async Task<long> AnsweredAsync(long after = 0)
        {
            await UntilAsync(() => _sent > Math.Max(after, _passed) && _heldAck >= _sent);
            lock (_lock)
            {
                return _sent;
            }
        }

        public void Release()
        {
            lock (_lock)
            {
                Holding = false;
                foreach (var frame in _held)
                {
                    _passed = Math.Max(_passed, AckOf(frame.Text));
                    Pass(_browser!, frame);
                }

                _held.Clear();
            }
        }

        private async Task UntilAsync(Func<bool> done)
        {
            while (true)
            {
                Task moved;
                lock (_lock)
                {
                    if (done())
                    {
                        return;
                    }

                    moved = _moved.Task;
                }

                await moved;
            }
        }

        // Called under _lock: wakes whoever waits on a change.
        private void Moved()
        {
            var was = _moved;
            _moved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            was.TrySetResult();
        }

        // The seq a host ack answers, or 0.
        private static long AckOf(string? text)
        {
            if (text is null || !text.Contains("\"ack\"", StringComparison.Ordinal))
            {
                return 0;
            }

            using var json = JsonDocument.Parse(text);
            return json.RootElement.TryGetProperty("type", out var type) && type.GetString() == "ack"
                   && json.RootElement.TryGetProperty("seq", out var seq) ? seq.GetInt64() : 0;
        }

        // The newest event seq a frame from the page carries — itself, or a batch's — or 0.
        private static long SeqOf(string? text)
        {
            if (text is null)
            {
                return 0;
            }

            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return 0;
            }

            var newest = root.TryGetProperty("seq", out var seq) && seq.ValueKind == JsonValueKind.Number ? seq.GetInt64() : 0;
            if (root.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Array)
            {
                foreach (var one in events.EnumerateArray())
                {
                    if (one.ValueKind == JsonValueKind.Object && one.TryGetProperty("seq", out var inner) && inner.ValueKind == JsonValueKind.Number)
                    {
                        newest = Math.Max(newest, inner.GetInt64());
                    }
                }
            }

            return newest;
        }

        private static void Pass(IWebSocketRoute to, IWebSocketFrame frame)
        {
            if (frame.Text is { } text)
            {
                to.Send(text);
            }
            else
            {
                to.Send(frame.Binary!);
            }
        }
    }
}

/// <summary>A page whose every save says so in a toast that stays long enough to be pressed by hand; its toasts stand in a stack, as shadcn's do.</summary>
public sealed partial class SaysSavedPage : Component
{
    private int _saved;

    protected override Component? HeadAssets => Markup.Title["saves"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Ui.Button.Id("save").OnClick(Save)["Save"],
        P.Id("saved")[$"saved={_saved}"],
        Ui.Toaster
    ];

    private void Save()
    {
        _saved++;
        Toast.Success($"Saved {_saved}.").For(TimeSpan.FromSeconds(60));
    }
}

/// <summary>The same, and each toast has an action of the app's own that counts its presses.</summary>
public sealed partial class SaysSavedWithUndoPage : Component
{
    private int _saved;
    private int _undone;

    protected override Component? HeadAssets => Markup.Title["saves"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Ui.Button.Id("save").OnClick(Save)["Save"],
        P.Id("undone")[$"undone={_undone}"],
        Ui.Toaster
    ];

    private void Save()
    {
        _saved++;
        Toast.Success($"Saved {_saved}.").For(TimeSpan.FromSeconds(60)).Action("Undo", () => _undone++);
    }
}
