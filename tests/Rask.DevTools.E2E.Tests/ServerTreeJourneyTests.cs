using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.DevTools.E2E.Tests.Apps;
using Rask.DevTools.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.DevTools.E2E.Tests;

/// <summary>
///     The Tree tab against a real Server page: the box a row draws on the page, a pick that goes the other way without
///     the click reaching the app, and the detail pane filled from the live probe.
/// </summary>
/// <remarks>
///     What the pane draws from a snapshot — a secret prop withheld as <c>••••</c>, the context a component reads and
///     provides, following a read to its provider — is proven in-process by <c>Rask.DevTools.Tests</c>
///     (<c>DevToolsTreeTabDetailsTests</c>, <c>DevToolsContextCaptureTests</c>); this journey proves the live page
///     reaches the pane.
/// </remarks>
[Collection(DevToolsHostCollection.Name)]
public sealed class ServerTreeJourneyTests(PlaywrightFixture playwright)
{
    [Fact]
    public async Task A_tree_row_boxes_what_its_component_rendered_a_pick_selects_without_reaching_the_app_and_the_pane_shows_its_props()
    {
        await using var host = await DevToolsServerHost.StartAsync<BoardApp>();
        await using var journey = await Journey.StartAsync(playwright.Browser, "devtools", nameof(ServerTreeJourneyTests));
        DevToolsPage devTools = null!;

        await journey.StepAsync("the panel opens on the Tree tab", async () =>
        {
            devTools = await DevToolsPage.OpenAsync(journey.Page, host.BaseUrl + "/");
            await devTools.OpenPanelAsync();
            await devTools.ShowTabAsync("Tree");
            await DevToolsPage.Step("the tree", () => Expect(devTools.Panel.GetByRole(AriaRole.Tree)).ToBeVisibleAsync(DevToolsPage.Visible));
        });

        await journey.StepAsync("pointing at a row boxes exactly what that component rendered", async () =>
        {
            await Row(devTools, "Tag the release").HoverAsync();

            await Expect(devTools.Page.Locator("rask-devtools .hl-label")).ToHaveTextAsync(new Regex("^BoardRow"), DevToolsPage.Text);
            await BoxSettlesOnAsync(devTools, "Tag the release");
            var box = await devTools.Page.Locator("rask-devtools .hl").BoundingBoxAsync();
            var row = await devTools.Page.Locator("#board li", new() { HasText = "Tag the release" }).BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.NotNull(row);
            Assert.InRange(box!.X, row!.X - 1, row.X + 1);
            Assert.InRange(box.Y, row.Y - 1, row.Y + 1);
            Assert.InRange(box.Width, row.Width - 2, row.Width + 2);
            Assert.InRange(box.Height, row.Height - 2, row.Height + 2);
        });

        await journey.StepAsync("a pick selects the nearest component in the tree and the click never reaches the app", async () =>
        {
            var button = await devTools.Page.Locator("#add-task").BoundingBoxAsync();
            Assert.NotNull(button);
            await devTools.Panel.GetByRole(AriaRole.Button, new() { Name = "Pick" }).ClickAsync();
            await DevToolsPage.Step("Pick, pressed", () => Expect(devTools.Panel.Locator("[aria-pressed=\"true\"]", new() { HasText = "Pick" })).ToBeVisibleAsync(DevToolsPage.Visible));

            // By the pointer, not the element: while picking, a glass over the page takes every pointer event, which is
            // what keeps the click from the app. The button is the board's own markup, so the board is what is picked.
            var (x, y) = (button!.X + (button.Width / 2), button.Y + (button.Height / 2));
            await devTools.Page.Mouse.MoveAsync(x, y, new() { Steps = 4 });
            await Expect(devTools.Page.Locator("rask-devtools .hl-label")).ToHaveTextAsync(new Regex("^Board\\b"), DevToolsPage.Text);
            await devTools.Page.Mouse.ClickAsync(x, y);

            await Expect(Details(devTools).Locator(".font-semibold").First).ToHaveTextAsync("Board", DevToolsPage.Text);
            await Expect(devTools.Page.Locator("#board li")).ToHaveCountAsync(2);
            await DevToolsPage.Step("Pick, released", () => Expect(devTools.Panel.Locator("[aria-pressed=\"false\"]", new() { HasText = "Pick" })).ToBeVisibleAsync(DevToolsPage.Visible));
        });

        await journey.StepAsync("a selected row's props reach the detail pane from the live page", async () =>
        {
            await Row(devTools, "DeployCard").ClickAsync();
            await Expect(Details(devTools)).ToContainTextAsync("staging", DevToolsPage.Contains);
        });
    }

    // Waits until the box starts where the board's row with this text does. The label cannot say so: both rows are a
    // BoardRow of one size, and the hover is two hovers when the tree row is below the fold of the drawer. Bringing it
    // into view scrolls the panel under a pointer still resting where the Tree tab was clicked, the browser reports
    // whichever row that leaves there, and the row asked for is boxed a frame later. A box that never arrives is left
    // to the assertions after this, which say where it was instead.
    private static async Task BoxSettlesOnAsync(DevToolsPage devTools, string rowText)
    {
        try
        {
            await devTools.Page.WaitForFunctionAsync(
                """
                text => {
                    const box = document.querySelector('rask-devtools')?.shadowRoot?.querySelector('.hl');
                    const row = [...document.querySelectorAll('#board li')].find(li => li.textContent.includes(text));
                    return !!box && !box.hidden && !!row
                        && Math.abs(box.getBoundingClientRect().top - row.getBoundingClientRect().top) <= 1;
                }
                """,
                rowText,
                new() { Timeout = (float)DevToolsPage.Wait.TotalMilliseconds });
        }
        catch (TimeoutException)
        {
            // Not this method's failure to report: the caller measures the box next.
        }
    }

    // A tree row by the text on it: a component's type or one of its prop values.
    private static ILocator Row(DevToolsPage devTools, string text) =>
        devTools.Panel.Locator("[role=treeitem]", new() { HasText = text }).Last.Locator(".rask-devtools-row").First;

    private static ILocator Details(DevToolsPage devTools) => devTools.Panel.Locator("[data-rask-devtools-details]");
}
