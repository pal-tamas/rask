using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>shadcn's Data Table example in a browser: the sortable heading is a button in a th, and the th says which way it is sorted.</summary>
public sealed class UiDataTableSortBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_press_on_the_email_heading_sorts_and_the_th_says_aria_sort_each_way()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(UiDataTableSortBrowserTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        await page.GotoAsync(app.BaseUrl + "/view/data-table-demo");
        var heading = page.Locator("th", new() { Has = page.GetByRole(AriaRole.Button, new() { Name = "Email" }) });
        var emails = page.Locator("tbody tr td:nth-child(3)");

        await journey.StepAsync("unsorted, the heading says none", async () =>
        {
            await Expect(heading).ToHaveAttributeAsync("aria-sort", "none");
        });

        await journey.StepAsync("the first press sorts ascending and the rows follow", async () =>
        {
            await heading.GetByRole(AriaRole.Button).ClickAsync();
            await Expect(heading).ToHaveAttributeAsync("aria-sort", "ascending");
            var rows = await emails.AllInnerTextsAsync();

            Assert.Equal(rows.OrderBy(r => r, StringComparer.OrdinalIgnoreCase), rows);
        });

        await journey.StepAsync("the second press sorts descending", async () =>
        {
            await heading.GetByRole(AriaRole.Button).ClickAsync();
            await Expect(heading).ToHaveAttributeAsync("aria-sort", "descending");
            var rows = await emails.AllInnerTextsAsync();

            Assert.Equal(rows.OrderByDescending(r => r, StringComparer.OrdinalIgnoreCase), rows);
        });
    }
}
