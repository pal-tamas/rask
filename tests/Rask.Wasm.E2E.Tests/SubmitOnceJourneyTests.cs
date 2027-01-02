using Microsoft.Playwright;
using Rask.Server.E2E.Tests;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A form in WebAssembly submits once at a time too: the same page and the same gestures as the Server host's
///     <c>SubmitOnceTests</c>, and a press while a slow save runs in the browser's own process.
/// </summary>
public sealed class SubmitOnceJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_form_saves_once_for_a_gesture_once_for_each_press_and_once_while_a_save_runs()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(SubmitOnceJourneyTests), new());
        var page = journey.Page;
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);

        await journey.StepAsync("the page boots", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/submit-once");
            await Expect(page.Locator("#save")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        });

        await journey.StepAsync("a double click saves once", () => SubmitOnceJourneys.ADoubleClickSavesOnceAsync(page, 0));
        await journey.StepAsync("Enter held down saves once", () => SubmitOnceJourneys.AHeldEnterSavesOnceAsync(page, 2));
        await journey.StepAsync("two presses save twice", () => SubmitOnceJourneys.TwoPressesSaveTwiceAsync(page, 4));
        await journey.StepAsync("a refused double click leaves the form ready", () =>
            SubmitOnceJourneys.ADoubleClickThatIsRefusedLeavesTheFormReadyAsync(page, 8));
        await journey.StepAsync("a press while a slow save runs saves nothing more", async () =>
        {
            await page.ClickAsync("#slow");
            await Expect(page.Locator("#mode")).ToHaveTextAsync("slow");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#save")).ToBeDisabledAsync();
            await page.EvaluateAsync("() => document.getElementById('save').form.requestSubmit()");
            await SubmitOnceJourneys.SavedInAllAsync(page, 10);
            await page.ClickAsync("#save");
            await SubmitOnceJourneys.SavedInAllAsync(page, 11);
            Assert.Empty(errors);
        });
    }
}
