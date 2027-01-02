using Microsoft.Playwright;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A browser page checks what it showed, as a server page does (<c>ShownVersionParityTests</c> on the server): in the
///     trimmed bundle, a note the page loaded by hand and someone changed elsewhere is not written over by the page's
///     version-less <c>Note.Retitle(id, …)</c>. The reader is told so in Rask's sentence, the field keeps what they saw,
///     the toast's Reload loads it again, and the next save goes through.
/// </summary>
public sealed class ShownVersionJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Refused = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 90_000 };
    private static readonly LocatorAssertionsToHaveTextOptions Soon = new() { Timeout = 30_000 };

    [Fact]
    public async Task A_save_over_a_note_changed_elsewhere_is_refused_keeps_what_was_shown_and_goes_through_after_the_reload()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(ShownVersionJourneyTests), new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = journey.Page;
        var title = page.Locator("#shown-title");
        var toast = page.Locator("[data-ui-toast-dialog]");

        await journey.StepAsync("the page loads its note by hand", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/shown");
            try
            {
                await Expect(title).ToHaveTextAsync("first", Boot);
            }
            catch (PlaywrightException error)
            {
                throw new InvalidOperationException(
                    "The page never showed its note: " + await page.InnerTextAsync("body")
                    + "\nConsole:\n  " + string.Join("\n  ", journey.Console), error);
            }
        });

        await journey.StepAsync("a save after the note changed elsewhere is refused and the field keeps what was shown", async () =>
        {
            await page.ClickAsync("#elsewhere");
            await Expect(page.Locator("#elsewhere-done")).ToHaveTextAsync("changed elsewhere", Soon);
            await page.ClickAsync("#save");

            await Expect(toast.GetByText(Refused)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await Expect(title).ToHaveTextAsync("first", Soon);
        });

        await journey.StepAsync("the toast's Reload loads the note again and the next save goes through", async () =>
        {
            await toast.GetByRole(AriaRole.Button, new() { Name = "Reload" }).ClickAsync();
            await Expect(title).ToHaveTextAsync("elsewhere", Soon);

            await page.ClickAsync("#save");

            await Expect(title).ToHaveTextAsync("elsewhere!", Soon);
        });
    }
}
