using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The kit's list steps in a real browser, on one list: a heading orders it and a second press turns it round, a filter in force is a badge a press lets go,
///     two of them are cleared together, a page is turned, a row is deleted after the question, and a day is typed beside the calendar that opens from it (what is typed is read, and what is no day is refused in words, in the kit's tests).
/// </summary>
public sealed class ListStepsJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#question";

    [Fact]
    public async Task A_list_is_sorted_filtered_cleared_paged_and_deleted_from_and_a_day_is_typed()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(ListStepsJourneyTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        await page.GotoAsync(app.BaseUrl + "/steps");

        await journey.StepAsync("a heading orders the list and the next press turns it round", async () =>
        {
            await page.Locator("th a", new() { HasText = "Number" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"\?sort=Number$"));
            await page.Locator("th a", new() { HasText = "Number" }).ClickAsync();

            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"sort=Number&dir=descending$"));
            await Expect(page.Locator("tbody tr").First.Locator("td").First).ToHaveTextAsync("Row 23");
            await Expect(page.Locator("th[aria-sort=descending]")).ToHaveCountAsync(1);
        });
        await journey.StepAsync("a filter in force is a badge, and a press lets it go", async () =>
        {
            await page.FillAsync("#name", "Row 1");

            await Expect(page.Locator("[data-slot=filter-chips] a")).ToContainTextAsync("Name: Row 1");
            await page.Locator("[data-slot=filter-chips] a").ClickAsync();
            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveCountAsync(0);
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"sort=Number&dir=descending$"));
        });
        await journey.StepAsync("two filters are cleared together and the order stays", async () =>
        {
            await page.FillAsync("#name", "Row");
            await page.FillAsync("#minimum", "4");
            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveCountAsync(3);

            await page.Locator("[data-slot=filter-chips] a", new() { HasText = "Clear filters" }).ClickAsync();

            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveCountAsync(0);
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"sort=Number&dir=descending$"));
        });
        await journey.StepAsync("a page is turned and the summary says which rows are shown", async () =>
        {
            await page.Locator("[aria-label='Go to next page']").ClickAsync();

            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"page=2$"));
            await Expect(page.Locator(".ui-pagination-summary")).ToContainTextAsync("11");
        });
        await journey.StepAsync("a row is deleted after the question names it", async () =>
        {
            await page.Locator("[data-slot=dropdown-menu-trigger]").First.ClickAsync();
            await page.Locator("[data-slot=dropdown-menu-item]").First.ClickAsync();

            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=message]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^Delete Row \d+\?$"));
            await page.Locator(Dialog + " [data-rask-confirm-dialog=go]").ClickAsync();
            await Expect(page.Locator("#deleted")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^deleted=Row \d+$"));
        });
        await journey.StepAsync("a day is typed beside its calendar, which opens on a press", async () =>
        {
            var day = page.Locator("input[data-rask-day-typed]");
            await day.FillAsync("20270105");
            await day.PressAsync("Tab");

            await page.GetByRole(AriaRole.Button, new() { Name = "Calendar" }).ClickAsync();

            await Expect(page.Locator("[data-slot=calendar] [role=grid]")).ToBeVisibleAsync();
        });
    }
}
