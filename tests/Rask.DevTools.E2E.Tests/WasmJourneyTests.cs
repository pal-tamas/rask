using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.DevTools.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.DevTools.E2E.Tests;

/// <summary>
///     The devtools on a WASM page: the panel is a second session in the page's own runtime, drawn into a frame the page
///     writes, with nothing on a server to ask. The same pill, the same tabs, the same page reading.
/// </summary>
/// <remarks>
///     Outside <see cref="DevToolsHostCollection" />: it starts no server host, so the process-wide probe that keeps
///     those journeys one at a time is not its concern, and it runs alongside them.
/// </remarks>
public sealed class WasmJourneyTests(PlaywrightFixture playwright, WasmFixtureHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<WasmFixtureHost>
{
    [Fact]
    public async Task The_panel_lists_the_pages_click_boxes_and_picks_its_component_without_the_page_counting_it_and_lists_a_thrown_handler()
    {
        await using var journey = await Journey.StartAsync(playwright.Browser, "devtools", nameof(WasmJourneyTests));
        DevToolsPage devTools = null!;
        var counter = journey.Page.Locator("#fixture-counter p");

        await journey.StepAsync("the panel lists the page's click and the frame that answered it", async () =>
        {
            devTools = await DevToolsPage.OpenAsync(journey.Page, host.BaseUrl + "/");
            await devTools.OpenPanelAsync();

            await devTools.Page.ClickAsync("#fixture-click");
            await Expect(counter).ToHaveTextAsync("clicks=1", DevToolsPage.Text);
            await DevToolsPage.Step("the click row", () => Expect(devTools.Panel.Locator("tbody tr", new() { HasText = "click" }).First).ToBeVisibleAsync(DevToolsPage.Visible));
            await DevToolsPage.Step("the frame row", () => Expect(devTools.Panel.Locator("tbody tr", new() { HasText = "frame" }).First).ToBeVisibleAsync(DevToolsPage.Visible));
        });

        await journey.StepAsync("the shortcut pressed with the focus inside the panel's own frame still closes the dock", async () =>
        {
            await devTools.Tab("Wire").FocusAsync();
            await devTools.Page.Keyboard.PressAsync("Control+Shift+KeyD");
            await Expect(devTools.Drawer).ToBeHiddenAsync(new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });
        });

        await journey.StepAsync("a tree row boxes its component", async () =>
        {
            await devTools.OpenPanelAsync();
            await devTools.ShowTabAsync("Tree");

            var row = devTools.Panel.Locator("[role=treeitem]", new() { HasText = "FixtureCounter" }).Last.Locator(".rask-devtools-row").First;
            await row.HoverAsync();
            await Expect(devTools.Page.Locator("rask-devtools .hl-label")).ToHaveTextAsync(new Regex("^FixtureCounter"), DevToolsPage.Text);
            var box = await devTools.Page.Locator("rask-devtools .hl").BoundingBoxAsync();
            var drawn = await devTools.Page.Locator("#fixture-counter").BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.NotNull(drawn);
            Assert.InRange(box!.Y, drawn!.Y - 1, drawn.Y + 1);
            Assert.InRange(box.Height, drawn.Height - 2, drawn.Height + 2);
        });

        await journey.StepAsync("a pick selects the component without the page counting the click", async () =>
        {
            var button = await devTools.Page.Locator("#fixture-click").BoundingBoxAsync();
            await devTools.Panel.GetByRole(AriaRole.Button, new() { Name = "Pick" }).ClickAsync();
            await DevToolsPage.Step("the panel's Pick, pressed", () => Expect(devTools.Panel.Locator("[aria-pressed=\"true\"]", new() { HasText = "Pick" })).ToBeVisibleAsync(DevToolsPage.Visible));
            var (x, y) = (button!.X + (button.Width / 2), button.Y + (button.Height / 2));
            await devTools.Page.Mouse.MoveAsync(x, y, new() { Steps = 4 });
            await Expect(devTools.Page.Locator("rask-devtools .hl-label")).ToHaveTextAsync(new Regex("^FixtureCounter"), DevToolsPage.Text);
            await devTools.Page.Mouse.ClickAsync(x, y);

            await DevToolsPage.Step("the picked component's details", () => Expect(devTools.Panel.Locator("[data-rask-devtools-details]")).ToContainTextAsync("Step", DevToolsPage.Contains));
            // Still the one click of the first step: the pick's click never reached the page.
            await Expect(counter).ToHaveTextAsync("clicks=1");
        });

        await journey.StepAsync("a handler that throws is counted on the closed pill and listed on the Errors tab", async () =>
        {
            await devTools.Page.Keyboard.PressAsync("Control+Shift+KeyD");
            await Expect(devTools.Drawer).ToBeHiddenAsync(new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });

            await devTools.Page.ClickAsync("#fixture-throw");
            await Expect(devTools.Page.Locator("rask-devtools .dot")).ToHaveTextAsync("1", DevToolsPage.Text);

            await devTools.Pill.ClickAsync();
            await devTools.ShowTabAsync("Errors");
            var errors = devTools.Panel.Locator("body");
            await DevToolsPage.Step("the Errors tab's entry", () => Expect(errors).ToContainTextAsync("failed on purpose", DevToolsPage.Contains));
            await DevToolsPage.Step("the Errors tab's source", () => Expect(errors).ToContainTextAsync("App", DevToolsPage.Contains));
        });
    }
}
