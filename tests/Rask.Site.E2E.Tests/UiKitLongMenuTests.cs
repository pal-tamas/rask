using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     <c>Ui.RowActions</c>' long menu on the WASM site (the row actions page's "A long menu"): eighteen actions in named
///     groups, opened from a row at the top, in the middle and at the bottom of a desktop and of a short phone. The menu's
///     box is inside the viewport, it opens at its first action, scrolls to its last, and the arrow keys bring every action
///     they reach into view. The same reading as the Server suite's <c>ATallRowMenuTests</c>. One journey over one load of
///     the page.
/// </summary>
public sealed class UiKitLongMenuTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    private ILocator Rows => Page.Locator("[data-testid='ui-row-actions-long'] #url-printers tbody tr");

    [Fact]
    public Task A_long_row_menu_fits_the_viewport_from_any_row_scrolls_to_its_last_action_and_keeps_each_arrowed_action_in_view() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenUiPageAsync("row-actions", "Row actions");
        await Expect(Rows).ToHaveCountAsync(10);

        foreach (var (width, height) in new[] { (1280, 800), (390, 600) })
        {
            // The menu is placed each time it opens, so a resize needs no reload.
            await Page.SetViewportSizeAsync(width, height);
            foreach (var where in new[] { TallMenus.Top, TallMenus.Middle, TallMenus.Bottom })
            {
                await StepAsync($"at {width}x{height}, opened by a press from the {where} row it fits the viewport, opens at its first action and scrolls to its last", async () =>
                {
                    var trigger = await TallMenus.TriggerAsync(Rows, where);

                    await trigger.ClickAsync();
                    var opened = await TallMenus.OpenedAsync(Page);
                    var reach = await TallMenus.ScrolledThroughAsync(Page);

                    TallMenus.AssertFits(opened, width, height);
                    Assert.Equal(0d, opened.ScrollTop);
                    Assert.True(opened.FirstInside, $"the first action is not in the menu's box as it opens: {opened}");
                    Assert.Equal(TallMenus.Rows, reach.Count);
                    Assert.All(reach, inside => Assert.True(inside, $"an action scrolled into view is not in the menu's box: {string.Join(",", reach)}"));
                    await CloseAsync();
                });

                await StepAsync($"at {width}x{height}, opened by the keyboard from the {where} row it focuses its first action and the arrows keep each in view", async () =>
                {
                    var trigger = await TallMenus.TriggerAsync(Rows, where);

                    await trigger.FocusAsync();
                    await Page.Keyboard.PressAsync("ArrowDown");
                    var opened = await TallMenus.OpenedAsync(Page);
                    var walk = await TallMenus.WalkedAsync(Page);

                    TallMenus.AssertFits(opened, width, height);
                    Assert.True(opened.FirstFocused, $"the first action does not have focus: {opened}");
                    Assert.True(opened.FirstInside, $"the first action is not in the menu's box as it opens: {opened}");
                    Assert.Equal(2 * TallMenus.Rows - 1, walk.Count);
                    Assert.All(walk, step => Assert.True(step.Inside, $"a focused action is out of the menu's box: {string.Join(" | ", walk)}"));
                    Assert.Equal(TallMenus.Rows, walk.Select(step => step.Key).Distinct().Count());
                    await CloseAsync();
                });
            }
        }
    });

    // Puts the open menu back as a fresh load has it — scrolled to its top, then shut — because the next step opens the
    // same row's menu again (or another), and TallMenus reads THE open menu and expects it to open at its top.
    private async Task CloseAsync()
    {
        await Page.EvaluateAsync("() => { document.querySelector('[role=menu]:popover-open').scrollTop = 0; }");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator("[role=menu]:popover-open")).ToHaveCountAsync(0);
    }
}
