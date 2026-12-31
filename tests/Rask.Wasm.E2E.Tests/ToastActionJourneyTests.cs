using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>A toast's button redraws the page that said it in the browser host too: the same page and walk as the server's <c>ToastActionTests</c>.</summary>
public sealed class ToastActionJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_toasts_button_redraws_the_page_that_said_it()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(ToastActionJourneyTests));
        var page = journey.Page;

        await journey.StepAsync("the page boots", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/toast-action");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 0, idle", new() { Timeout = 90_000 });
        });
        await journey.StepAsync("a handler that is done at once", () => ToastActionJourneys.RedrawsThePageThatSaidItAsync(page));
        await journey.StepAsync("one that awaits", () => ToastActionJourneys.ShowsWhatAnAwaitingHandlerChangesAsItGoesAsync(page));
        await journey.StepAsync("one that holds no component", () => ToastActionJourneys.RedrawsForAHandlerThatHoldsNoComponentAsync(page));
        await journey.StepAsync("one whose page is gone", () => ToastActionJourneys.RunsAfterThePageIsLeftAsync(page));
    }
}
