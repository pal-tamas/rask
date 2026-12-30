using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     What the kit's table, tabs and chart say to a screen reader and do for the keyboard, in a browser, on the WASM
///     site: <c>aria-sort</c> on the sorted heading, the scroll marks a sticky column's shadow is drawn on, Home and End
///     in a row of tabs, and a chart's drawing described by rows no one sees — at a desktop's width and a phone's, in
///     the light and the dark (owner, 2026-11-10).
/// </summary>
/// <remarks>
///     Two journeys, one per screen, each opening the table, tabs and chart pages once. Which tables ask for scroll marks,
///     a disabled tab, and the line chart's name and the rows that describe it are <c>Rask.Old.Tests</c>'
///     <c>UiTableTests</c>, <c>UiTabsTests</c> and <c>UiChartTests</c>.
/// </remarks>
public sealed class UiKitAccessibilityTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task On_a_desktop_in_the_light_the_table_tabs_and_chart_speak_and_answer_the_keyboard() =>
        RunAsync(() => WalkAsync(1280, 720, ColorScheme.Light));

    [Fact]
    public Task On_a_phone_in_the_dark_the_table_tabs_and_chart_speak_and_answer_the_keyboard() =>
        RunAsync(() => WalkAsync(390, 844, ColorScheme.Dark));

    private async Task WalkAsync(int width, int height, ColorScheme scheme)
    {
        await Page.SetViewportSizeAsync(width, height);
        await Page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = scheme });
        await OpenUiPageAsync("table", "Table");

        await StepAsync("the sorted heading says which way and moves with a keyboard sort", async () =>
        {
            var table = Page.Locator("[data-testid='ui-table-sortable'] table");
            var date = table.Locator("th", new() { HasText = "Date" });
            var status = table.Locator("th", new() { HasText = "Status" });
            await table.ScrollIntoViewIfNeededAsync();
            await Expect(table.Locator("th[aria-sort]")).ToHaveCountAsync(1);
            await Expect(date).ToHaveAttributeAsync("aria-sort", "descending");

            await status.Locator("button").FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(status).ToHaveAttributeAsync("aria-sort", "ascending");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(status).ToHaveAttributeAsync("aria-sort", "descending");
            await Expect(table.Locator("th[aria-sort]")).ToHaveCountAsync(1);
            Assert.Null(await date.GetAttributeAsync("aria-sort"));
            Assert.Null(await table.Locator("th", new() { HasText = "Customer" }).GetAttributeAsync("aria-sort"));
        });

        await StepAsync("a list page says the sort its address holds", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-table-list']");
            var supplier = scope.Locator("th", new() { HasText = "Supplier" });
            var city = scope.Locator("th", new() { HasText = "City" });
            await scope.ScrollIntoViewIfNeededAsync();
            await Expect(supplier).ToHaveAttributeAsync("aria-sort", "ascending");

            await city.Locator("button").FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(city).ToHaveAttributeAsync("aria-sort", "ascending", new() { Timeout = 15_000 });
            await Page.Keyboard.PressAsync("Enter");

            await Expect(city).ToHaveAttributeAsync("aria-sort", "descending", new() { Timeout = 15_000 });
            Assert.Null(await supplier.GetAttributeAsync("aria-sort"));
        });

        await StepAsync("a sticky column's scroll area is marked for the sides that hide columns", async () =>
        {
            // Last on the table page: it widens the area's box for good.
            var area = Page.Locator("[data-testid='ui-table-sticky'] [data-rask-scroll-edges]");
            var id = area.Locator("tbody td").First;
            await area.ScrollIntoViewIfNeededAsync();
            const string shadow = "el => getComputedStyle(el, '::after').boxShadow";

            // At its start: the columns past its right edge are hidden, nothing is under the sticky first column.
            await Expect(area).ToHaveAttributeAsync("data-scrolled-left", "");
            await Expect(area).Not.ToHaveAttributeAsync("data-scrolled-right", "");
            Assert.Equal("none", await id.EvaluateAsync<string>(shadow));

            await area.EvaluateAsync("el => el.scrollTo(40, 0)");
            await Expect(area).ToHaveAttributeAsync("data-scrolled-right", "");
            await Expect(area).ToHaveAttributeAsync("data-scrolled-left", "");
            await Page.WaitForFunctionAsync("el => getComputedStyle(el, '::after').boxShadow !== 'none'", await id.ElementHandleAsync());

            await area.EvaluateAsync("el => el.scrollTo(el.scrollWidth, 0)");
            await Expect(area).ToHaveAttributeAsync("data-scrolled-right", "");
            await Expect(area).Not.ToHaveAttributeAsync("data-scrolled-left", "");

            // Its box made wide enough for every column: nothing is hidden, and the shadow goes.
            await area.EvaluateAsync("el => { el.parentElement.style.maxWidth = 'none'; el.parentElement.style.width = '3000px'; }");
            await Expect(area).Not.ToHaveAttributeAsync("data-scrolled-right", "");
            await Expect(area).Not.ToHaveAttributeAsync("data-scrolled-left", "");
            Assert.Equal("none", await id.EvaluateAsync<string>(shadow));
        });

        await StepAsync("Home and End select the first and last tab from the keyboard", async () =>
        {
            await OpenUiPageAsync("tabs", "Tabs");
            var scope = Page.Locator("[data-testid='ui-tabs']");
            var state = scope.Locator("[data-testid='ui-tabs-state']");
            var (profile, billing) = (Tab(scope, "Profile"), Tab(scope, "Billing"));
            await profile.FocusAsync();

            await Page.Keyboard.PressAsync("End");
            await Expect(state).ToHaveTextAsync("Selected: billing.");
            await Expect(billing).ToBeFocusedAsync();
            await Expect(billing).ToHaveAttributeAsync("aria-selected", "true");
            await Page.Keyboard.PressAsync("Home");

            await Expect(state).ToHaveTextAsync("Selected: profile.");
            await Expect(profile).ToBeFocusedAsync();
            await Expect(profile).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(billing).ToHaveAttributeAsync("tabindex", "-1");
        });

        await StepAsync("Home and End pass over a disabled tab", async () =>
        {
            var tabs = Page.Locator("[data-testid='ui-tabs-disabled'] [role='tab']");
            var (open, archived, failed) = (tabs.Nth(0), tabs.Nth(1), tabs.Nth(2));
            await open.FocusAsync();

            await Page.Keyboard.PressAsync("End");
            await Expect(failed).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("Home");

            await Expect(open).ToBeFocusedAsync();
            await Expect(open).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(archived).ToHaveAttributeAsync("aria-selected", "false");
        });

        await StepAsync("a chart's drawing is described by rows no one sees, and every chart is named as an image", async () =>
        {
            await OpenUiPageAsync("chart", "Chart");
            var line = Page.Locator("[data-testid='ui-chart-line'] [data-ui-chart] svg[role='img']");
            var lines = Page.Locator("[data-testid='ui-chart-lines'] [data-ui-chart] svg[role='img']");
            await line.ScrollIntoViewIfNeededAsync();
            await Expect(line).ToHaveAttributeAsync("aria-describedby", new System.Text.RegularExpressions.Regex("."), new() { Timeout = 15_000 });

            var described = await line.GetAttributeAsync("aria-describedby");
            var table = Page.Locator($"table#{described}");
            await Expect(table).ToBeAttachedAsync();
            var box = (await table.Locator("xpath=..").BoundingBoxAsync())!;
            Assert.True(box.Width <= 1 && box.Height <= 1, $"the rows' table shows: {box.Width}x{box.Height}.");
            await lines.ScrollIntoViewIfNeededAsync();
            await Expect(lines).ToHaveAttributeAsync("aria-label", new System.Text.RegularExpressions.Regex(
                "^Line chart: Twitter, Facebook, Instagram\\. 5 data points, .+ Values from 9% to 59%\\.$"), new() { Timeout = 15_000 });
            await Expect(Page.Locator("[data-testid='ui-chart-pie'] svg[role='img']").First).ToHaveAttributeAsync(
                "aria-label", new System.Text.RegularExpressions.Regex("^(Pie|Donut) chart: Value\\. \\d+ slices"), new() { Timeout = 15_000 });
        });
    }

    private static ILocator Tab(ILocator scope, string name) => scope.GetByRole(AriaRole.Tab, new LocatorGetByRoleOptions { Name = name });
}
