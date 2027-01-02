using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     What is left of a page of the kit on paper (<c>src/Rask.Ui/Styles/paper.css</c>, <c>PaperPage</c> in tests/Rask.Ui.Sample), and that none of it reaches the
///     screen. That a table runs on over the sheets is Rask.Pdf's to prove (<c>KitPrintTests</c>).
/// </summary>
public sealed class PaperTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task What_is_pressed_stays_off_the_paper_and_what_is_read_is_on_it()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(PaperTests));
        var page = journey.Page;
        string[] chrome = ["#new", "[data-slot=sidebar]", "header"];

        await journey.StepAsync("on the screen everything stands, and a closed item is closed", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/paper");
            await page.WaitForRask();
            foreach (var part in chrome.Append("#sorted svg").Append("#unsorted svg"))
            {
                await Expect(page.Locator(part).First).ToBeVisibleAsync();
            }

            await Expect(page.GetByText("Thirty days.")).ToBeHiddenAsync();
        });
        await journey.StepAsync("printed, the chrome is gone and the closed item is open", async () =>
        {
            await page.EmulateMediaAsync(new() { Media = Media.Print });
            foreach (var part in chrome)
            {
                await Expect(page.Locator(part).First).ToBeHiddenAsync();
            }

            await Expect(page.GetByText("Thirty days.")).ToBeVisibleAsync();
            await Expect(page.Locator("#signed")).ToBeVisibleAsync();
        });
        await journey.StepAsync("a heading keeps its words, and its arrow only where the list is sorted by it", async () =>
        {
            await Expect(page.GetByText("Number")).ToBeVisibleAsync();
            await Expect(page.GetByText("Place")).ToBeVisibleAsync();
            await Expect(page.Locator("#sorted svg")).ToBeVisibleAsync();
            await Expect(page.Locator("#unsorted svg")).ToBeHiddenAsync();
        });
        await journey.StepAsync("a box ticked and a badge print their colour with the browser's backgrounds off", async () =>
        {
            await Expect(page.Locator("#paid")).ToHaveCSSAsync("print-color-adjust", "exact");
            await Expect(page.Locator("#state")).ToHaveCSSAsync("print-color-adjust", "exact");
        });
    }
}
