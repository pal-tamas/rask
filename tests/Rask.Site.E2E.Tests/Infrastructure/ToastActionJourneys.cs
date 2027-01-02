using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>What a reader sees of a toast's button on <c>ToastActionPage</c>, whichever host draws it.</summary>
internal static class ToastActionJourneys
{
    internal static async Task RedrawsThePageThatSaidItAsync(IPage page)
    {
        await page.ClickAsync("#say");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save anyway" }).ClickAsync();

        await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 1, idle");
    }

    internal static async Task ShowsWhatAnAwaitingHandlerChangesAsItGoesAsync(IPage page)
    {
        await page.EvaluateAsync("() => { const until = new Promise(done => window.store = done); window.stored = () => until; }");
        await page.ClickAsync("#say-slow");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save slowly" }).ClickAsync();

        await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 1, saving");
        await page.EvaluateAsync("() => window.store()");
        await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 2, idle");
    }

    internal static async Task RedrawsForAHandlerThatHoldsNoComponentAsync(IPage page)
    {
        await page.ClickAsync("#say-local");
        await page.GetByRole(AriaRole.Button, new() { Name = "Add ten" }).ClickAsync();

        await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 12, idle");
    }

    internal static async Task RunsAfterThePageIsLeftAsync(IPage page)
    {
        await page.ClickAsync("#say");
        await page.ClickAsync("#leave");
        await Expect(page.Locator("#left")).ToHaveTextAsync("left");
        var button = page.GetByRole(AriaRole.Button, new() { Name = "Save anyway" });
        await button.ClickAsync();

        // It ran and took its toast down, and nothing took the page down.
        await Expect(button).ToHaveCountAsync(0);
        await Expect(page.Locator("#left")).ToHaveTextAsync("left");
    }
}
