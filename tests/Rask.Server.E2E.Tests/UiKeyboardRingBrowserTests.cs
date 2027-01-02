using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every control Tab reaches in a list that is wider than a phone is ringed by shadcn's keyboard ring (a box-shadow around its box, none
///     for a press), and nothing around it cuts the ring: it lies inside the table's scroll frame, whichever edge the control sits at. At 1280 and
///     390, in the light and in the dark.
/// </summary>
/// <remarks>
///     The app-accent ring of the old kit is not held here. What shadcn draws (probed on ui.shadcn.com, Input and Checkbox, 2027-01-02) is a box-shadow
///     ring of 3px in its ring colour at half strength, outside the box and no outline; Rask.Ui's sheet draws a solid 2px outline inset in the box
///     (offset -2px) and no shadow. Either is a ring by keyboard and neither is cut here; that the two differ is not held or hidden by this test.
/// </remarks>
public sealed class UiKeyboardRingBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Where Tab stands: whether it is ringed by a shadow, and how far that reaches beyond the box, against the table's frame.
    private const string Look = """
        () => {
            const el = document.activeElement;
            const frame = el.closest('[data-slot=table-container]');
            const s = getComputedStyle(el);
            const shadow = Math.max(0, ...(s.boxShadow.match(/(-?\d+(?:\.\d+)?)px/g) ?? []).map(px => Math.abs(parseFloat(px))));
            const drawnOutline = s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0;
            // How far the ring reaches past the box: a shadow's spread, an outline's offset and width (a negative offset keeps it inside).
            const spread = Math.max(shadow, drawnOutline ? Math.max(0, parseFloat(s.outlineOffset) + parseFloat(s.outlineWidth)) : 0);
            const b = el.getBoundingClientRect();
            const f = frame?.getBoundingClientRect();
            return {
                name: el.id || el.tagName,
                visible: el.matches(':focus-visible'),
                ringed: shadow > 0 || drawnOutline,
                spread,
                cut: f ? (b.left - spread < f.left || b.right + spread > f.right || b.top - spread < f.top || b.bottom + spread > f.bottom) : false,
                inTable: !!frame
            };
        }
        """;

    [Theory]
    [InlineData(1280, false)]
    [InlineData(1280, true)]
    [InlineData(390, false)]
    [InlineData(390, true)]
    public async Task Every_control_in_a_list_is_ringed_by_the_keyboard_and_the_tables_frame_cuts_none_of_the_ring(int width, bool dark)
    {
        await using var session = await HookSession.OpenAsync<RingListPage>(playwright, new() { ViewportSize = new() { Width = width, Height = 800 } }, journey: nameof(UiKeyboardRingBrowserTests) + "." + width + (dark ? "-dark" : ""));
        var page = session.Page;
        await session.HooksLoadedAsync();
        if (dark)
        {
            await page.EvaluateAsync("() => document.documentElement.classList.add('dark')");
        }

        await session.StepAsync("Tab walks the list and each stop is ringed and not cut", async () =>
        {
            await page.Locator("#before").FocusAsync();
            var faults = new List<string>();
            var stops = 0;
            for (var tab = 0; tab < 14; tab++)
            {
                await page.Keyboard.PressAsync("Tab");
                var look = await page.EvaluateAsync<System.Text.Json.JsonElement>(Look);
                if (!look.GetProperty("inTable").GetBoolean())
                {
                    continue;
                }

                stops++;
                var name = look.GetProperty("name").GetString();
                if (!look.GetProperty("visible").GetBoolean() || !look.GetProperty("ringed").GetBoolean())
                {
                    faults.Add($"{name}: no ring by keyboard ({look})");
                }

                if (look.GetProperty("cut").GetBoolean())
                {
                    faults.Add($"{name}: the ring is cut by the table's frame ({look})");
                }
            }

            Assert.True(stops >= 6, $"only {stops} stops were walked");
            Assert.True(faults.Count == 0, string.Join('\n', faults));
            Assert.Empty(session.PageErrors);
        });
    }
}

/// <summary>A list wider than a phone: a field, a tick and a menu button in every row.</summary>
public sealed partial class RingListPage : Component
{
    protected override Component? HeadAssets => [Markup.Title["a list with fields"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Class("p-4")[
            Ui.Button.Id("before")["Before"],
            Ui.Table.Class("min-w-[40rem]")[
                Ui.TableHeader[Ui.TableRow[Ui.TableHead["Quantity"], Ui.TableHead["Picked"], Ui.TableHead["Actions"]]],
                Ui.TableBody[new[] { 1, 2, 3 }.Select(id => Ui.TableRow.Key(id)[
                    Ui.TableCell[Ui.Input.Value((id * 10).ToString(System.Globalization.CultureInfo.InvariantCulture)).Id("qty-" + id)],
                    Ui.TableCell[Ui.Checkbox.Id("pick-" + id).Aria("label", "Pick " + id)],
                    Ui.TableCell[
                        Ui.DropdownMenu[
                            Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Id("more-" + id).Aria("label", "Actions " + id)["⋯"]],
                            Ui.DropdownMenuContent[Ui.DropdownMenuItem["Edit"]]
                        ]
                    ]
                ])]
            ]
        ];
}
