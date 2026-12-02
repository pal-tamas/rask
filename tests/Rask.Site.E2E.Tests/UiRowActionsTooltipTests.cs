using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The ⋯ of <c>Ui.RowActions</c> on the UI tab wears the tooltip "Actions". Its menu, opened with the mouse and closed
///     by a pick, a click outside or Escape, hands focus back to it — and that is no keyboard navigation, so the tooltip
///     stays shut. A Tab onto the ⋯ shows it, inside the viewport, over the table's scroller and the sticky cell. One
///     journey over one load of the page, at a desktop's width and then a phone's.
/// </summary>
public sealed class UiRowActionsTooltipTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    private ILocator Rows => Page.Locator("[data-testid='ui-row-actions-menu'] #urm-suppliers tbody tr");

    [Fact]
    public Task The_row_menu_button_shows_its_tooltip_by_Tab_and_not_after_a_mouse_closed_menu_hands_focus_back() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(1280, 844);
        await OpenUiPageAsync("row-actions", "Row actions");

        foreach (var width in new[] { 1280, 390 })
        {
            // The menu and the tooltip are placed each time they open, so a resize needs no reload.
            await Page.SetViewportSizeAsync(width, 844);
            foreach (var close in new[] { "pick", "outside", "escape" })
            {
                await StepAsync($"at {width} px, a menu the mouse opened and a {close} closed hands focus back to its button without its tooltip", async () =>
                {
                    var row = Rows.Filter(new() { HasText = "Bothman" });
                    var trigger = row.GetByRole(AriaRole.Button, new() { Name = "Actions" });
                    var menu = row.Locator("[role=menu]");
                    await trigger.ScrollIntoViewIfNeededAsync();

                    await TooltipWalk.CloseByMouseShowsNoTooltipAsync(Page, trigger, menu, menu.GetByRole(AriaRole.Menuitem, new() { Name = "Choose" }), row.Locator("td").First, close);
                });
            }

            // Last at each width: it leaves the tooltip open and focus on the button, which the next width's first walk
            // takes away again with its own Tab from outside the tooltip.
            await StepAsync($"at {width} px, a Tab onto the button shows its tooltip inside the viewport over the scroller", async () =>
            {
                var trigger = Rows.First.GetByRole(AriaRole.Button, new() { Name = "Actions" });
                await trigger.ScrollIntoViewIfNeededAsync();

                await TooltipWalk.TabShowsTooltipInViewAsync(Page, trigger);
            });
        }
    });
}
