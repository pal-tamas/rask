using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     THE KEYBOARD RING on the Server host (owner, 2026-11-10): an app's list, wider than a phone, its ⋯ held in the table's
///     sticky last cell, drew Safari's blue ring there, cut by the table's scroll frame. Every control Tab reaches on
///     an app's shapes is ringed in the accent and nothing around it cuts the ring — at 1280 and 390, light and dark.
/// </summary>
/// <remarks>
///     Two journeys, one per page: the list swept at each width and scheme, and the row menu in its sticky cell — its
///     ring and a press at 1280, its ring and the cell's edge at 390. A width is the page's viewport, set before the
///     page is loaded again for it.
/// </remarks>
public sealed class KeyboardRingTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly (int Width, bool Dark)[] Looks = [(1280, false), (1280, true), (390, false), (390, true)];

    [Fact]
    public async Task Every_control_on_a_list_is_ringed_in_the_accent_and_the_tables_frame_cuts_none_of_it_at_every_width_and_scheme()
    {
        await using var session = await HookSession.OpenAsync<KeyboardRingPage>(playwright, Viewport(1280), journey: nameof(KeyboardRingTests));
        var page = session.Page;

        foreach (var (width, dark) in Looks)
        {
            await session.StepAsync($"every control on a list at {width}, {(dark ? "dark" : "light")}, is ringed in the accent and the table's frame cuts none of it", async () =>
            {
                await LoadAsync(session, width, dark);

                var (faults, stops) = await KeyboardRing.SweepAsync(page, "body");

                Assert.True(stops >= 12, $"only {stops} stops were walked");
                Assert.True(faults.Count == 0, string.Join('\n', faults));
                Assert.Empty(session.PageErrors);
            });
        }
    }

    [Fact]
    public async Task The_row_menu_in_its_sticky_cell_is_ringed_inside_its_own_box_by_keyboard_and_not_by_a_press()
    {
        await using var session = await HookSession.OpenAsync<StickyActionsPage>(playwright, Viewport(1280), journey: nameof(KeyboardRingTests) + "-sticky-actions");
        var page = session.Page;
        var more = page.Locator("[data-ui-row-actions] [data-ui-button]").First;

        await session.StepAsync("at 1280 the row menu's ring is the accent inside its own box in the sticky cell", async () =>
        {
            await LoadAsync(session, 1280, dark: false);

            await RowMenuIsRingedInsideItsBoxAsync(session, more);
        });

        await session.StepAsync("a press on the row menu draws no ring", async () =>
        {
            await LoadAsync(session, 1280, dark: false);

            await more.ClickAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.Mouse.ClickAsync(1, 1);
            await more.ClickAsync();

            await Expect(more).ToHaveCSSAsync("outline-style", "none");
        });

        await session.StepAsync("at 390 the row menu's ring is the accent inside its own box in the sticky cell", async () =>
        {
            await LoadAsync(session, 390, dark: false);

            await RowMenuIsRingedInsideItsBoxAsync(session, more);
        });

        await session.StepAsync("the sticky actions stay flush with the frame's edge on a phone", async () =>
        {
            await LoadAsync(session, 390, dark: false);

            var edges = await page.Locator("[data-ui-table]").EvaluateAsync<double[]>(
                "t => { const f = t.parentElement; f.scrollLeft = 80; const r = f.getBoundingClientRect(); const cell = t.querySelector('[data-ui-row-actions]').getBoundingClientRect();"
                + " return [r.left + f.clientLeft + f.clientWidth, cell.right, f.scrollWidth - f.clientWidth]; }");

            Assert.True(edges[2] > 0, "the list does not scroll sideways at 390");
            Assert.True(Math.Abs(edges[1] - edges[0]) <= 0.5, $"frame {edges[0]} cell {edges[1]}");
        });
    }

    private static async Task RowMenuIsRingedInsideItsBoxAsync(HookSession session, ILocator more)
    {
        var page = session.Page;

        await session.TabToAsync("[data-ui-row-actions] [data-ui-button]");

        await Expect(more).ToBeFocusedAsync();
        await Expect(more).ToHaveCSSAsync("outline-style", "solid");
        await Expect(more).ToHaveCSSAsync("outline-width", "2px");
        await Expect(more).ToHaveCSSAsync("outline-offset", "-2px");
        Assert.Equal(await AccentAsync(page), await more.EvaluateAsync<string>("el => getComputedStyle(el).outlineColor"));
        var (faults, _) = await KeyboardRing.SweepAsync(page, "body");
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    }

    private static Task<string> AccentAsync(IPage page) => page.EvaluateAsync<string>(
        "() => { const i = document.body.appendChild(document.createElement('i')); i.style.color = 'var(--color-old-accent)'; const c = getComputedStyle(i).color; i.remove(); return c; }");

    private static BrowserNewContextOptions Viewport(int width) => new() { ViewportSize = new() { Width = width, Height = 844 } };

    // The page loaded afresh at the width (a phone's, or a desktop's) in the scheme, its hooks run and its rows drawn.
    private static async Task LoadAsync(HookSession session, int width, bool dark)
    {
        var page = session.Page;
        await page.SetViewportSizeAsync(width, 844);
        await page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
        await KeyboardRing.SchemeAsync(page, dark);
        await Expect(page.Locator("tbody tr").First).ToBeVisibleAsync();
    }
}

/// <summary>
///     An app's list and what stands round it: a first column that is a link and a box, the ⋯ in the sticky last cell, the
///     tabs over it, a primary and a ghost button, a switch, a list sorted by its first and last headings, and the pages
///     under it — each at a scroll frame's edge.
/// </summary>
public sealed partial class KeyboardRingPage : Component
{
    private const string AtTheEdge = "sticky right-0 z-10 edge-ground";

    protected override Component? HeadAssets =>
        [Markup.Title["every control of a list, by keyboard"], Markup.Style[Raw.Value(UiStylesheet.Css + ".min-w-160{min-width:40rem}.sticky{position:sticky}.right-0{right:0}.z-10{z-index:10}.edge-ground{background-color:#fff}.p-4{padding:1rem}.dark .edge-ground{background-color:#18181b}.dark body{background:#18181b}")]];

    protected override Component? Render() =>
        Div.Class("p-4")[
            Ui.Tabs.Pills.Key("tabs")[Ui.Tab.Key("all").Name("all")["Mind"], Ui.Tab.Key("open").Name("open")["Nyitott"], Ui.Tab.Key("closed").Name("closed")["Lezárt"]],
            Div.Class("p-4")[
                Ui.Button.Key("new").Primary["Új beszállító"],
                Ui.Button.Key("export").Ghost.Icon(Ui.IconName.ArrowDownTray).Tooltip("Export"),
                Ui.Switch.Value(false).Key("active").Label("Csak aktív")
            ],
            Ui.Table.Class("w-full min-w-160")[
                Ui.TableColumns[
                    Ui.TableColumn[Span.Class("sr-only")["Kijelölés"]],
                    Ui.TableColumn["Megnevezés"],
                    Ui.TableColumn["Adószám"],
                    Ui.TableColumn.End.Class(AtTheEdge)[Span.Class("sr-only")["Műveletek"]]
                ],
                Ui.TableRows[new[] { 1, 2, 3 }.Select(id => Ui.TableRow.Key(id)[
                    Ui.TableCell[Ui.Checkbox.Key("pick").Name("pick" + id)],
                    Ui.TableCell[Ui.Link.Key("name").Href(new Rask.Core.Routing.RouteUrl("/" + id))["Beszállító " + id]],
                    Ui.TableCell["1234567" + id],
                    Ui.RowActions.Key(id).Edit(new Rask.Core.Routing.RouteUrl("/" + id))
                ])]
            ],
            Ui.Table.Key("sorted")[
                Ui.TableColumns[Ui.TableColumn.Key("name").Sortable()["Név"], Ui.TableColumn.Key("sum").End.Sortable()["Összeg"]],
                Ui.TableRows[Ui.TableRow.Key("one")[Ui.TableCell["Beszállító 1"], Ui.TableCell.End["12 000"]]]
            ],
            Ui.Pagination.Paginator(new UiPaginator { Page = 1, PerPage = 20, Total = 60 }).Key("pages")
        ];
}
