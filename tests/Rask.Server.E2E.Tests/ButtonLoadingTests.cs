using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Components;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a one-element test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A button waiting on its own server handler says so, in a real browser, and is not pressed twice.
/// </summary>
/// <remarks>
///     <para>
///         <c>LoadingStateTests</c> proves the module's rules in node over a fake clock. What only a browser proves is
///         the wiring: that the Server runtime begins a ticket for the press it sends, ends it on that seq's ack, and
///         that the render the handler causes does not strip the mark while the ack is still on its way.
///     </para>
///     <para>
///         One journey over one page: the slow save, the stepper that opts out, then — loaded again on the page's
///         own clock — the fast counter.
///     </para>
/// </remarks>
public sealed class ButtonLoadingTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Settled = new() { Timeout = 15_000 };

    // Bounds a hang, never the work.
    private static readonly TimeSpan Hang = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_slow_handler_marks_its_button_an_opted_out_one_never_and_a_fast_one_never_flashes_the_mark()
    {
        SlowSavePage.Stored = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await LiveServerHost.StartAsync<SlowSavePage>(blockWebSockets: false);
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(ButtonLoadingTests));
        var page = journey.Page;
        await page.GotoAsync(host.BaseUrl + "/");

        await journey.StepAsync("a slow handler marks its button until it is done and drops a second press", async () =>
        {
            await Expect(page.Locator("#saves")).ToHaveTextAsync("saves=0", Settled);

            var save = page.Locator("#save");
            await save.FocusAsync();
            await page.Keyboard.PressAsync("Enter");

            // Past the 200 ms delay and still inside the handler, which waits for this test: marked, busy, and still focused.
            await Expect(save).ToHaveAttributeAsync("data-loading", "", new() { Timeout = 5_000 });
            await Expect(save).ToHaveAttributeAsync("aria-busy", "true");
            Assert.True(await save.EvaluateAsync<bool>("el => document.activeElement === el"), "the press threw focus off the button");

            // A second press by keyboard while it visibly waits is the double submit this exists to stop.
            await page.Keyboard.PressAsync("Enter");
            SlowSavePage.Stored.SetResult();

            await Expect(page.Locator("#saves")).ToHaveTextAsync("saves=1", Settled);
            await Expect(save).Not.ToHaveAttributeAsync("data-loading", "", new() { Timeout = 5_000 });
            await Expect(save).Not.ToHaveAttributeAsync("aria-busy", "true");

            // Give a dropped press every chance to have been sent anyway before asserting it was not.
            await page.WaitForTimeoutAsync(1_500);
            await Expect(page.Locator("#saves")).ToHaveTextAsync("saves=1");
        });

        await journey.StepAsync("an opted-out button is never marked and every press goes through", async () =>
        {
            await Expect(page.Locator("#steps")).ToHaveTextAsync("steps=0", Settled);

            var step = page.Locator("#step");
            await step.FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await page.WaitForTimeoutAsync(400);

            await Expect(step).Not.ToHaveAttributeAsync("data-loading", "");
            await page.Keyboard.PressAsync("Enter");

            // Presses on a stepper are meant to queue: both handlers run.
            await Expect(page.Locator("#steps")).ToHaveTextAsync("steps=2", Settled);
        });

        // "Fast" is page time, not the machine's: the page's clock is the test's and stopped (PageClock), so both
        // presses are answered inside the 200 ms however long a loaded runner takes to carry them (#1208).
        await journey.StepAsync("a fast handler never shows the mark", async () =>
        {
            // The page loaded again with its clock the test's, and the acks of its new socket counted.
            var acks = 0;
            var bothAcked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            page.WebSocket += (_, socket) => socket.FrameReceived += (_, frame) =>
            {
                if (frame.Text?.StartsWith("{\"type\":\"ack\"", StringComparison.Ordinal) == true
                    && Interlocked.Increment(ref acks) == 2)
                {
                    bothAcked.TrySetResult();
                }
            };
            await PageClock.Install(page);
            await page.GotoAsync(host.BaseUrl + "/");
            await Expect(page.Locator("#bumps")).ToHaveTextAsync("bumps=0", Settled);
            // Recorded by an observer rather than polled, so a mark that came and went between two polls still counts.
            await page.EvaluateAsync("""
                () => {
                    window.__marked = false;
                    new MutationObserver(() => {
                        if (document.querySelector('#bump[data-loading]')) window.__marked = true;
                    }).observe(document.body, { attributes: true, subtree: true, childList: true });
                }
                """);
            await PageClock.StopAsync(page);

            await page.ClickAsync("#bump");
            await page.ClickAsync("#bump");
            await Expect(page.Locator("#bumps")).ToHaveTextAsync("bumps=2", Settled);
            await bothAcked.Task.WaitAsync(Hang, TestContext.Current.CancellationToken);
            // Both presses are answered, so the second of page time that follows has no mark left to make.
            await page.Clock.RunForAsync(1_000);

            Assert.False(await page.EvaluateAsync<bool>("() => window.__marked"), "a fast handler flashed the loading mark");
        });
    }
}

/// <summary>A save that takes a while, a counter that does not, and a stepper that opts out.</summary>
public sealed partial class SlowSavePage : Component
{
    /// <summary>What a save waits for: the test says when, no clock.</summary>
    internal static TaskCompletionSource Stored { get; set; } = new();

    private int _saves;
    private int _bumps;
    private int _steps;

    protected override Component? HeadAssets => Markup.Title["loading"];
    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("saves")[$"saves={_saves}"],
        Button.Id("save").OnClick(async () =>
        {
            await Stored.Task;
            _saves++;
        })["save"],
        P.Id("bumps")[$"bumps={_bumps}"],
        Button.Id("bump").OnClick(() => _bumps++)["bump"],
        P.Id("steps")[$"steps={_steps}"],
        Button.Id("step").Data("rask-loading", "off").OnClick(async () =>
        {
            await Task.Delay(600);
            _steps++;
        })["step"]
    ];
}
