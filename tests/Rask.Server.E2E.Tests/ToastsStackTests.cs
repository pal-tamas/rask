using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A save's toast while the one before it is still up — in Flux's place on its own, beside it in a stack — and the
///     earlier one closing as that save is answered takes only itself down.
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
    private const string Dialog = ":is([data-ui-toast], [data-ui-toast-group]) [data-ui-toast-dialog]";

    [Fact]
    public async Task A_lone_toast_closing_as_the_next_save_is_answered_leaves_the_new_one_showing_alone()
    {
        await using var staged = await StagedAsync<SaysSavedPage>();
        var page = staged.Session.Page;

        await staged.Session.StepAsync("a toast closing as the next save is answered leaves the new one", () => staged.CloseFirstAsTheSecondIsAnsweredAsync());

        await staged.Session.StepAsync("a lone toast shows one at a time, as Flux's", async () =>
        {
            await page.ClickAsync("#save");
            await Expect(page.Locator(Dialog)).ToContainTextAsync("Saved 3.");
            await Expect(page.Locator(Dialog)).ToHaveCountAsync(1);
        });
    }

    [Fact]
    public async Task A_stacked_toast_closing_as_the_next_save_is_answered_takes_only_itself_down_and_the_stack_keeps_every_toast()
    {
        await using var staged = await StagedAsync<SaysSavedInAStackPage>();
        var page = staged.Session.Page;

        await staged.Session.StepAsync("a stacked toast closing as the next save is answered takes only itself down", () => staged.CloseFirstAsTheSecondIsAnsweredAsync());

        await staged.Session.StepAsync("the stack keeps every toast raised, as Flux's", async () =>
        {
            for (var i = 3; i <= 6; i++)
            {
                await page.ClickAsync("#save");
                await Expect(page.Locator(Dialog)).ToHaveCountAsync(i - 1);
            }

            var stacked = await page.Locator(Dialog).AllTextContentsAsync();
            Assert.Equal(["Saved 2.", "Saved 3.", "Saved 4.", "Saved 5.", "Saved 6."], stacked.Select(text => text.Trim()));
        });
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
        public async Task CloseFirstAsTheSecondIsAnsweredAsync()
        {
            var page = Session.Page;
            await page.ClickAsync("#save");
            await Expect(page.Locator(Dialog)).ToContainTextAsync("Saved 1.");
            await Held.SettledAsync();

            Held.Holding = true;
            await page.ClickAsync("#save");
            var save = await Held.AnsweredAsync();
            await page.Locator(Dialog + " [data-rask-dismiss]").EvaluateAsync("close => close.click()");
            await Held.AnsweredAsync(after: save);
            Held.Release();

            await Expect(page.Locator(Dialog)).ToHaveCountAsync(1);
            await Expect(page.Locator(Dialog)).ToContainTextAsync("Saved 2.");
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

/// <summary>A page whose every save says so in a toast that stays long enough to be pressed by hand.</summary>
public sealed partial class SaysSavedPage : Component
{
    private int _saved;

    protected override Component? HeadAssets => Markup.Title["saves"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Ui.Button.Primary.Id("save").OnClick(Save)["Save"],
        P.Id("saved")[$"saved={_saved}"],
        Ui.Toast
    ];

    private void Save()
    {
        _saved++;
        Toast.Success($"Saved {_saved}.").For(TimeSpan.FromSeconds(60));
    }
}

/// <summary>The same page, its toasts in a stack.</summary>
public sealed partial class SaysSavedInAStackPage : Component
{
    private int _saved;

    protected override Component? HeadAssets => Markup.Title["saves in a stack"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Ui.Button.Primary.Id("save").OnClick(Save)["Save"],
        P.Id("saved")[$"saved={_saved}"],
        Ui.ToastGroup[Ui.Toast]
    ];

    private void Save()
    {
        _saved++;
        Toast.Success($"Saved {_saved}.").For(TimeSpan.FromSeconds(60));
    }
}
