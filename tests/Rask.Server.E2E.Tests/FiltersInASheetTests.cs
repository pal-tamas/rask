using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Pickers in a sheet behind a button (<c>FiltersPage</c> in tests/Rask.Ui.Sample) read their tables once the sheet is open, and no sooner: the browser says
///     when (rask-hooks/list.ts).
/// </summary>
public sealed class FiltersInASheetTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task They_read_as_the_sheet_opens_keep_their_rows_and_one_drawn_into_the_open_sheet_reads_too()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(FiltersInASheetTests));
        var page = journey.Page;
        var sheet = page.GetByRole(AriaRole.Dialog, new() { Name = "Filters" });

        await journey.StepAsync("shut, nothing is read; open, each picker once", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/filters?supplier=7");
            await page.WaitForRask();
            Assert.Equal("", await Read());

            await page.GetByRole(AriaRole.Button, new() { Name = "Filters" }).ClickAsync();
            await Expect(sheet.GetByRole(AriaRole.Combobox, new() { Name = "Supplier" })).ToHaveValueAsync("Supplier 0007");
            await page.WaitForRask();
            Assert.Equal("Supplier Warehouse", await Read());
        });
        await journey.StepAsync("a row is picked", async () =>
        {
            await sheet.GetByRole(AriaRole.Combobox, new() { Name = "Warehouse" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Warehouse 0003" }).ClickAsync();
            await Expect(page.Locator("#chosen")).ToHaveTextAsync("supplier 7, warehouse 3");
        });
        await journey.StepAsync("opened again it reads nothing", async () =>
        {
            await sheet.GetByRole(AriaRole.Button, new() { Name = "Done" }).ClickAsync();
            await Expect(sheet).ToHaveCountAsync(0);
            await page.GetByRole(AriaRole.Button, new() { Name = "Filters" }).ClickAsync();
            await Expect(sheet).ToBeVisibleAsync();
            await page.WaitForRask();
            Assert.Equal("Supplier Warehouse", await Read());
        });
        await journey.StepAsync("one drawn into the open sheet, and one in a popover inside it", async () =>
        {
            await sheet.GetByRole(AriaRole.Button, new() { Name = "More" }).ClickAsync();
            await sheet.GetByRole(AriaRole.Combobox, new() { Name = "Driver" }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Option, new() { Name = "Driver 0002" })).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForRask();
            Assert.Equal("Supplier Warehouse Driver", await Read());

            await sheet.GetByRole(AriaRole.Button, new() { Name = "Lane" }).ClickAsync();
            await page.GetByRole(AriaRole.Combobox, new() { Name = "Lane" }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Option, new() { Name = "Lane 0002" })).ToBeVisibleAsync();
            Assert.Equal("Supplier Warehouse Driver Lane", await Read());
        });

        // Of another visit, which reads nothing itself.
        async Task<string> Read()
        {
            var answer = await page.APIRequest.GetAsync(app.BaseUrl + "/filters/read");
            var words = await answer.TextAsync();
            var from = words.IndexOf("<output", StringComparison.Ordinal);
            from = words.IndexOf('>', from) + 1;
            return words[from..words.IndexOf("</output>", from, StringComparison.Ordinal)];
        }
    }
}
