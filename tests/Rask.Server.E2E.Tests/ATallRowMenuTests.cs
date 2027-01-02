using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     An app's printers on a Server page: every row's ⋯ opens eighteen actions in three groups, taller than a phone. Opened from a
///     row at the top, in the middle and at the bottom of the viewport, the whole menu is reachable — its box inside the
///     viewport, held to the room there and scrolling inside, its first row in view as it opens, and every row the arrow
///     keys reach scrolled into view.
/// </summary>
/// <remarks>
///     One journey on one host: the page with no reset at three sizes, then at a phone's size and a desktop's the menu
///     opened by a press and by the keyboard from each of the three rows. Each menu is opened on a load of its own, as a
///     reader meets it: one left scrolled, or focus handed back to its ⋯ with its tooltip, is not what the next one starts from.
/// </remarks>
public sealed class ATallRowMenuTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly string[] Wheres = [TallMenus.Top, TallMenus.Middle, TallMenus.Bottom];

    [Fact]
    public async Task A_tall_row_menu_fits_the_viewport_and_reaches_every_row_by_a_press_and_by_the_keys()
    {
        await using var session = await HookSession.OpenAsync<TallRowMenuPage>(
            playwright, new() { ViewportSize = new() { Width = 390, Height = 600 } }, journey: nameof(ATallRowMenuTests));
        var page = session.Page;
        var firstLoad = true;

        // The page at `width` x `height`, loaded afresh unless the session's own load is still unused.
        async Task LoadAsync(int width, int height, bool reset)
        {
            await page.SetViewportSizeAsync(width, height);
            if (!firstLoad)
            {
                await page.GotoAsync(session.BaseUrl + "/");
            }

            firstLoad = false;
            await session.HooksLoadedAsync();
            if (reset)
            {
                // An app's own Tailwind brings its reset; this page has the kit's sheet alone, which carries it for a
                // document that says so.
                await page.EvaluateAsync("() => document.documentElement.setAttribute('data-rask-ui-document', '')");
            }

            await Expect(page.Locator("tbody tr")).ToHaveCountAsync(TallRowMenuPage.Count);
        }

        foreach (var (width, height) in new[] { (390, 600), (390, 844), (1280, 800) })
        {
            await session.StepAsync($"at {width} x {height}, on a page with no reset, a tall row menu keeps its padding and border inside the viewport", async () =>
            {
                await LoadAsync(width, height, reset: false);
                var trigger = await TallMenus.TriggerAsync(page.Locator("tbody tr"), TallMenus.Top);

                await trigger.ClickAsync();
                var opened = await TallMenus.OpenedAsync(page);

                Assert.Equal("content-box", await page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('[role=menu]:popover-open')).boxSizing"));
                Assert.True(opened.Capped, $"the menu is not held to a height: {opened}");
                TallMenus.AssertFits(opened, width, height);
                Assert.Equal(height - 5d, Math.Round(opened.Y + opened.Height));
            });
        }

        foreach (var (width, height) in new[] { (390, 600), (1280, 800) })
        {
            foreach (var where in Wheres)
            {
                await session.StepAsync($"at {width} x {height}, a tall row menu opened by a press at the {where} fits the viewport and scrolls to its last row", async () =>
                {
                    await LoadAsync(width, height, reset: true);
                    var trigger = await TallMenus.TriggerAsync(page.Locator("tbody tr"), where);

                    await trigger.ClickAsync();
                    var opened = await TallMenus.OpenedAsync(page);
                    var reach = await TallMenus.ScrolledThroughAsync(page);

                    TallMenus.AssertFits(opened, width, height);
                    Assert.Equal(0d, opened.ScrollTop);
                    Assert.True(opened.FirstInside, $"the first row is not in the menu's box as it opens: {opened}");
                    Assert.Equal(TallMenus.Rows, reach.Count);
                    Assert.All(reach, inside => Assert.True(inside, $"a row scrolled into view is not in the menu's box: {string.Join(",", reach)}"));
                });
            }

            foreach (var where in Wheres)
            {
                await session.StepAsync($"at {width} x {height}, a tall row menu opened by the keyboard at the {where} focuses its first row and the arrows keep each row in view", async () =>
                {
                    await LoadAsync(width, height, reset: true);
                    var trigger = await TallMenus.TriggerAsync(page.Locator("tbody tr"), where);

                    // Focus from the keyboard shows the ⋯'s tooltip, which marks the button expanded: the menu still opens.
                    await trigger.FocusAsync();
                    await page.Keyboard.PressAsync("ArrowDown");
                    var opened = await TallMenus.OpenedAsync(page);
                    var walk = await TallMenus.WalkedAsync(page);

                    TallMenus.AssertFits(opened, width, height);
                    Assert.True(opened.FirstFocused, $"the first row does not have focus: {opened}");
                    Assert.True(opened.FirstInside, $"the first row is not in the menu's box as it opens: {opened}");
                    Assert.Equal(2 * TallMenus.Rows - 1, walk.Count);
                    Assert.All(walk, step => Assert.True(step.Inside, $"a focused row is out of the menu's box: {string.Join(" | ", walk)}"));
                    Assert.Equal(TallMenus.Rows, walk.Select(step => step.Key).Distinct().Count());
                });
            }
        }
    }
}

/// <summary>An app's printers: a list whose every row has a ⋯ of eighteen actions in three groups.</summary>
public sealed partial class TallRowMenuPage : Component
{
    internal const int Count = 24;

    protected override Component? HeadAssets =>
        [Markup.Title["a list with tall row menus"], Markup.Style[Raw.Value(UiStylesheet.Css + ".p-4{padding:1rem}.h-12{height:3rem}")]];

    protected override Component? Render() =>
        Div.Class("p-4")[
            Ui.Table.Class("w-full")[
                Ui.TableColumns[
                    Ui.TableColumn["Megnevezés"],
                    Ui.TableColumn.RowMenu
                ],
                Ui.TableRows[Enumerable.Range(1, Count).Select(id => Ui.TableRow.Key(id)[
                    Ui.TableCell[Div.Class("h-12")["Polc " + id]],
                    Ui.RowActions.Key(id).View(new Rask.Core.Routing.RouteUrl("/v/" + id)).Edit(new Rask.Core.Routing.RouteUrl("/" + id))
                        .Remove(() => { }, "Polc törlése")[
                            Ui.MenuGroup.Key("ask").Heading("Letöltés")[Enumerable.Range(1, 10).Select(i => Ui.MenuItem.Key("ask" + i)["Lekérdezés " + i])],
                            Ui.MenuGroup.Key("tell").Heading("Feltöltés")[Enumerable.Range(1, 4).Select(i => Ui.MenuItem.Key("tell" + i)["Feltöltés " + i])],
                            Ui.MenuGroup.Key("stopping")[Ui.MenuItem.Key("stop")["Megszakítás"]]
                        ]
                ])]
            ]
        ];
}
