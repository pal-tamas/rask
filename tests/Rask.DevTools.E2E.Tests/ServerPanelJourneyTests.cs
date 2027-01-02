using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.DevTools.E2E.Tests.Apps;
using Rask.DevTools.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.DevTools.E2E.Tests;

/// <summary>
///     The devtools on a Server page, the way a developer goes through them: the pill opens the panel, the Wire tab reads
///     the page's own traffic, Renders flashes what a click redrew, Perf times it, the dock is remembered across a
///     reload, and a handler that throws is counted on the closed pill and opened on the Errors tab.
/// </summary>
[Collection(DevToolsHostCollection.Name)]
public sealed partial class ServerPanelJourneyTests(PlaywrightFixture playwright)
{
    [Fact]
    public async Task The_panel_reads_the_pages_wire_renders_and_perf_keeps_its_dock_and_opens_a_thrown_handler_on_the_Errors_tab()
    {
        DevToolsGate.AssertOverlayAvailable();
        await using var host = await DevToolsServerHost.StartAsync<BoardApp>();
        await using var journey = await Journey.StartAsync(playwright.Browser, "devtools", nameof(ServerPanelJourneyTests));
        DevToolsPage devTools = null!;

        await journey.StepAsync("the pill opens the panel", async () =>
        {
            devTools = await DevToolsPage.OpenAsync(journey.Page, host.BaseUrl + "/");
            await Expect(devTools.Drawer).ToBeHiddenAsync();
            await devTools.OpenPanelAsync();
            await Expect(devTools.Drawer).ToBeVisibleAsync(DevToolsPage.Visible);
        });

        await journey.StepAsync("the Wire tab counts the page's click and frame but never the panel's own", async () =>
        {
            await devTools.Page.ClickAsync("#add-task");
            await Expect(devTools.Page.Locator("#board li")).ToHaveCountAsync(3, new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });
            await DevToolsPage.Step("Frames sent 1", () => Expect(devTools.Panel.GetByText(FramesSentOne()).First).ToBeVisibleAsync(DevToolsPage.Visible));
            await DevToolsPage.Step("the click row", () => Expect(devTools.Panel.Locator("tbody tr", new() { HasText = "click" }).First).ToBeVisibleAsync(DevToolsPage.Visible));

            // The panel is a live page too: switching its tabs sends frames of its own, none of which is the app's.
            await devTools.ShowTabAsync("Tree");
            await devTools.ShowTabAsync("Renders");
            await devTools.ShowTabAsync("Wire");
            await DevToolsPage.Step("still Frames sent 1", () => Expect(devTools.Panel.GetByText(FramesSentOne()).First).ToBeVisibleAsync(DevToolsPage.Visible));
        });

        await journey.StepAsync("with the flash on, a click is counted on the Renders tab and flashes both colours on the page", async () =>
        {
            await devTools.ShowTabAsync("Renders");
            // The switch's input is out of sight inside the label that draws it: its words are what a reader presses.
            await devTools.Panel.GetByText("Flash on the page").ClickAsync();
            await DevToolsPage.Step("the flash switch, on", () => Expect(devTools.Panel.GetByRole(AriaRole.Switch, new() { Name = "Flash on the page" })).ToBeCheckedAsync());
            await devTools.Page.WaitForFunctionAsync("() => localStorage.getItem('rask.devtools.flash') === 'on'");
            await devTools.Page.ClickAsync("#add-task");

            // Both colours: the board's render, and the row the click added to the page.
            await devTools.Page.WaitForFunctionAsync(
                """
                () => {
                    const root = document.querySelector("rask-devtools")?.shadowRoot;
                    const shown = selector => [...(root?.querySelectorAll(selector) ?? [])].filter(b => !b.hidden).length;
                    return shown(".fl-render") >= 1 && shown(".fl-dom") >= 1;
                }
                """,
                null,
                new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds, PollingInterval = 16 });
            await DevToolsPage.Step("the Board cell", () => Expect(devTools.Panel.GetByRole(AriaRole.Cell, new() { Name = "Board", Exact = true }).First)
                .ToBeVisibleAsync(DevToolsPage.Visible));
        });

        await journey.StepAsync("a click is a Perf row with the page's own patch time", async () =>
        {
            await devTools.ShowTabAsync("Perf");
            await devTools.Page.ClickAsync("#add-task");

            var click = devTools.Panel.Locator("tbody tr", new() { HasText = "click" }).First;
            await Expect(click).ToContainTextAsync("Board", DevToolsPage.Contains);
            // "…" stands in for a patch time the page has not reported yet; it is replaced once the page applied the frame.
            await Expect(click).Not.ToContainTextAsync("…", new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });
            await Expect(click).ToContainTextAsync("ms", DevToolsPage.Contains);
        });

        await journey.StepAsync("docked right and shut with the shortcut, a reload keeps the side it was docked on", async () =>
        {
            // Shut with the shortcut from the page: the app never sees the keys.
            await devTools.Page.Locator("rask-devtools").GetByRole(AriaRole.Button, new() { Name = "Right" }).ClickAsync();
            await devTools.Page.Keyboard.PressAsync("Control+Shift+KeyD");
            await Expect(devTools.Drawer).ToBeHiddenAsync(new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });

            await devTools.Page.ReloadAsync();
            await Expect(devTools.Pill).ToBeVisibleAsync(DevToolsPage.Visible);
            await devTools.Page.Keyboard.PressAsync("Control+Shift+KeyD");
            await Expect(devTools.Tab("Wire")).ToBeVisibleAsync(DevToolsPage.Visible);
            Assert.Equal("right", await devTools.Page.EvaluateAsync<string?>("() => localStorage.getItem('rask.devtools.dock')"));
        });

        await journey.StepAsync("a handler that throws is counted on the closed pill and the overlay opens it on the Errors tab", async () =>
        {
            // Shut the way a developer leaves it: the count arrives while the drawer is closed.
            await devTools.Page.Keyboard.PressAsync("Control+Shift+KeyD");
            await Expect(devTools.Drawer).ToBeHiddenAsync(new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });

            await devTools.Page.ClickAsync("#deploy-button");
            await Expect(devTools.Page.Locator("rask-devtools .dot")).ToHaveTextAsync("1", DevToolsPage.Text);

            var open = devTools.Page.Locator("[data-rask-dev-error] [data-rask-devtools-open]");
            await open.ClickAsync(new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });
            await DevToolsPage.Step("the panel's selected tab", () => Expect(devTools.Panel.Locator("[role=tab][aria-selected=\"true\"]")).ToContainTextAsync("Errors", DevToolsPage.Contains));
            var entry = devTools.Panel.Locator("body");
            await DevToolsPage.Step("the Errors tab's entry", () => Expect(entry).ToContainTextAsync("locked by another deploy", DevToolsPage.Contains));
            await DevToolsPage.Step("the Errors tab's component", () => Expect(entry).ToContainTextAsync("DeployCard", DevToolsPage.Contains));
        });
    }

    [GeneratedRegex(@"Frames sent\s*1\b")]
    private static partial Regex FramesSentOne();
}
