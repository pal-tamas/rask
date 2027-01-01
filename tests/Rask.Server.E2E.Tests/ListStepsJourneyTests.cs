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
        var day = page.Locator("input[data-rask-day-typed]");
        var refused = page.GetByText("Enter a valid date.");
        var required = page.GetByText("This field is required.");
        await journey.StepAsync("a day and a period left empty say so under their fields and nothing is saved", async () =>
        {
            await page.Locator("#save").ClickAsync();
            await page.WaitForTimeoutAsync(1500);

            var said = await page.Locator("form").InnerTextAsync();
            await File.WriteAllTextAsync(Path.Combine(Path.GetTempPath(), "said.txt"), said);
            Assert.True(said.Split("This field is required.").Length == 3, "under the fields: " + said);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("a period is picked from a preset and its message goes", async () =>
        {
            await page.GetByText("Choose a period").ClickAsync(new() { Timeout = 5000 });
            await page.GetByText("This month", new() { Exact = true }).ClickAsync(new() { Timeout = 5000 });
            await page.WaitForTimeoutAsync(1500);
            await File.WriteAllTextAsync(Path.Combine(Path.GetTempPath(), "said.txt"), await page.Locator("form").InnerTextAsync());

            var left = await page.Locator("form").InnerTextAsync();
            Assert.Equal(2, left.Split("This field is required.").Length);
        });
        await journey.StepAsync("what is no day is said in words and nothing is saved", async () =>
        {
            var said = Path.Combine(Path.GetTempPath(), "said.txt");
            try
            {
                await day.FillAsync("zzz");
                await day.PressAsync("Tab");
                await page.WaitForTimeoutAsync(2000);
                var text = await page.Locator("form").InnerTextAsync();
                await File.WriteAllTextAsync(said, text[..Math.Min(200, text.Length)] + "\nVALUE " + await day.InputValueAsync());
            }
            catch (Exception failure)
            {
                await File.WriteAllTextAsync(said, "FAILED " + failure.Message);
                throw;
            }

            await Expect(refused).ToBeVisibleAsync();

            await page.Locator("#save").ClickAsync();

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
            await Expect(refused).ToBeVisibleAsync();
        });
        await journey.StepAsync("digits alone, and a day and a month, are read", async () =>
        {
            await day.FillAsync("20270105");
            await day.PressAsync("Tab");
            await Expect(refused).ToHaveCountAsync(0);

            await day.FillAsync("0105");
            await day.PressAsync("Tab");
            await Expect(refused).ToHaveCountAsync(0);
        });
        await journey.StepAsync("with both read the form is saved, and the calendar opens beside the day", async () =>
        {
            await day.FillAsync("20270105");
            await day.PressAsync("Tab");
            await page.Locator("#save").ClickAsync();

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=1");
            await page.GetByRole(AriaRole.Button, new() { Name = "Calendar" }).ClickAsync();
            await Expect(page.Locator("[data-slot=calendar] [role=grid]").First).ToBeVisibleAsync();
        });
    }
}
