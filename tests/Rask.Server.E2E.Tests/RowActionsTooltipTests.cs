using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     An app's list on the Server host: the ⋯ of <c>Ui.RowActions</c> wears the tooltip "Actions", and its menu hands focus
///     back to it when it closes. That focus is no keyboard navigation, so the tooltip stays shut; a Tab onto the ⋯ shows
///     it, inside the viewport, over the scroller and the sticky cell it sits in. One journey over one load of the page,
///     at a desktop's width and then a phone's: the three closes, then the Tab.
/// </summary>
public sealed class RowActionsTooltipTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Trigger = "tbody tr:first-child [data-ui-row-actions] [data-ui-tooltip] > button";

    [Fact]
    public async Task The_row_menu_button_shows_its_tooltip_by_Tab_and_not_after_a_mouse_closed_menu_hands_focus_back()
    {
        await using var session = await HookSession.OpenAsync<RowActionsTooltipPage>(playwright, journey: nameof(RowActionsTooltipTests));
        var page = session.Page;
        await Expect(page.Locator("tbody tr")).ToHaveCountAsync(3);
        await session.HooksLoadedAsync();
        var picks = 0;

        foreach (var width in new[] { 1280, 390 })
        {
            // The menu and the tooltip are placed each time they open, so a resize needs no reload.
            await page.SetViewportSizeAsync(width, 800);
            foreach (var close in new[] { "pick", "outside", "escape" })
            {
                await session.StepAsync($"at {width} px, a menu the mouse opened and a {close} closed hands focus back to its button without its tooltip", async () =>
                {
                    var menu = page.Locator("tbody tr").First.Locator("[role=menu]");

                    await TooltipWalk.CloseByMouseShowsNoTooltipAsync(page, page.Locator(Trigger), menu, menu.Locator("[role=menuitem]").First, page.Locator("#edited"), close);

                    if (close == "pick")
                    {
                        picks++;
                        await Expect(page.Locator("#edited")).ToHaveTextAsync("Edited " + picks.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }

                    Assert.Empty(session.PageErrors);
                });
            }

            // Last at each width: it leaves the tooltip open and focus on the button, which the next width's first walk
            // takes away again with its own Tab from outside the tooltip.
            await session.StepAsync($"at {width} px, a Tab onto the button shows its tooltip inside the viewport over the scroller", async () =>
            {
                await TooltipWalk.TabShowsTooltipInViewAsync(page, page.Locator(Trigger));

                Assert.Empty(session.PageErrors);
            });
        }
    }
}

/// <summary>An app's list (<see cref="StickyActionsPage" />), its ⋯ editing in place so a pick stays on the page.</summary>
public sealed partial class RowActionsTooltipPage : Component
{
    private const string AtTheEdge = "sticky right-0 z-10 bg-white";
    private int _edited;

    protected override Component? HeadAssets =>
        [Markup.Title["a list whose actions wear a tooltip"], Markup.Style[Raw.Value(UiStylesheet.Css + ".min-w-160{min-width:40rem}.sticky{position:sticky}.right-0{right:0}.z-10{z-index:10}.bg-white{background-color:#fff}.p-4{padding:1rem}")]];

    protected override Component? Render() =>
        Div.Class("p-4")[
            P.Id("edited")["Edited " + _edited],
            Ui.Table.Class("w-full min-w-160")[
                Ui.TableColumns[
                    Ui.TableColumn["Megnevezés"],
                    Ui.TableColumn["Adószám"],
                    Ui.TableColumn.End.Class(AtTheEdge)[Span.Class("sr-only")["Műveletek"]]
                ],
                Ui.TableRows[new[] { 1, 2, 3 }.Select(id => Ui.TableRow.Key(id)[
                    Ui.TableCell["Beszállító " + id],
                    Ui.TableCell["1234567" + id],
                    Ui.RowActions.Key(id).OnEdit(() => _edited++)
                ])]
            ]
        ];
}
