using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form submits once at a time, whatever the save takes: held past the thirty seconds a button's spinner lasts and
///     over a dropped connection, and for one gesture where the save is faster than the hand.
/// </summary>
/// <remarks>
///     A press while a save of a second or so runs is <c>FormSubmitInFlightTests</c>'. What the host does with a submit the
///     browser should have held is <c>LateSubmitTests</c>' in Rask.Server.Tests.
/// </remarks>
[Collection("SubmitOncePage")] // its held save and its count are the process's: one class at a time
public sealed class SubmitOnceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_save_faster_than_the_hand_runs_once_for_a_gesture_and_once_for_each_press()
    {
        await using var session = await HookSession.OpenAsync<SubmitOncePage>(playwright, journey: nameof(SubmitOnceTests) + "-gesture");
        var page = session.Page;

        await session.StepAsync("a double click saves once", () => SubmitOnceJourneys.ADoubleClickSavesOnceAsync(page, 0));
        await session.StepAsync("Enter held down saves once", () => SubmitOnceJourneys.AHeldEnterSavesOnceAsync(page, 2));
        await session.StepAsync("two presses save twice", () => SubmitOnceJourneys.TwoPressesSaveTwiceAsync(page, 4));
        await session.StepAsync("a refused double click leaves the form ready", () =>
            SubmitOnceJourneys.ADoubleClickThatIsRefusedLeavesTheFormReadyAsync(page, 8));
        Assert.Empty(session.PageErrors);
    }

    [Fact]
    public async Task A_save_over_thirty_seconds_long_keeps_its_form_and_says_it_is_still_running()
    {
        await using var session = await OpenHeldAsync("-long", PageClock.Install);
        var page = session.Page;

        await session.StepAsync("thirty-one seconds into it the button is still held and still spins", async () =>
        {
            await page.ClickAsync("#save");
            await Expect(page.Locator("#save")).ToBeDisabledAsync();
            await page.Clock.FastForwardAsync(31_000);

            await HeldAndPressedAgainAsync(page);
        });

        await session.StepAsync("it saves once, and the next press saves again", () => SavesOnceMoreAsync(page));
    }

    [Fact]
    public async Task A_connection_dropped_in_a_running_save_comes_back_to_a_form_still_held()
    {
        await using var session = await OpenHeldAsync("-dropped", static page => page.AddInitScriptAsync(
            """
            window.__sockets = [];
            const send = WebSocket.prototype.send;
            WebSocket.prototype.send = function (data) {
                if (!window.__sockets.includes(this)) window.__sockets.push(this);
                return send.call(this, data);
            };
            """));
        var page = session.Page;

        await session.StepAsync("the connection drops and comes back while the save runs", async () =>
        {
            await page.ClickAsync("#save");
            await Expect(page.Locator("#save")).ToBeDisabledAsync();
            await page.EvaluateAsync("() => window.__sockets.forEach(socket => socket.close())");
            await page.WaitForFunctionAsync("() => window.__sockets.length > 1");

            await HeldAndPressedAgainAsync(page);
        });

        await session.StepAsync("it saves once, and the next press saves again", () => SavesOnceMoreAsync(page));
    }

    private async Task<HookSession> OpenHeldAsync(string journey, Func<IPage, Task> beforeLoad)
    {
        var session = await HookSession.OpenAsync<SubmitOncePage>(
            playwright, beforeLoad: beforeLoad, journey: nameof(SubmitOnceTests) + journey);
        while (SubmitOncePage.Finish.Wait(0))
        {
            // A release a failed test left behind finishes nothing here.
        }

        await session.Page.ClickAsync("#held");
        await Expect(session.Page.Locator("#mode")).ToHaveTextAsync("held");
        return session;
    }

    // Held, said to be busy, and pressed again by everything that can press: none of it is taken.
    private static async Task HeldAndPressedAgainAsync(IPage page)
    {
        await Expect(page.Locator("#save")).ToBeDisabledAsync();
        await Expect(page.Locator("#save[data-loading][aria-busy=true]")).ToHaveCountAsync(1);
        await Expect(page.Locator("#saves")).ToHaveTextAsync("saves=0");
        await page.EvaluateAsync("() => { const save = document.getElementById('save'); save.click(); save.form.requestSubmit(); }");
    }

    private static async Task SavesOnceMoreAsync(IPage page)
    {
        SubmitOncePage.Finish.Release();
        await SubmitOnceJourneys.SavedInAllAsync(page, 1);
        SubmitOncePage.Finish.Release();
        await page.ClickAsync("#save");
        await SubmitOnceJourneys.SavedInAllAsync(page, 2);
    }
}
