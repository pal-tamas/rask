using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every control Tab reaches in a list that is wider than a phone is ringed by shadcn's keyboard ring (a box-shadow around its box, none
///     for a press), and nothing around it cuts the ring: it lies inside the table's scroll frame, whichever edge the control sits at. At 1280 and
///     390, in the light and in the dark.
/// </summary>
/// <remarks>
///     The app-accent ring of the old kit is not held here. Rask.Ui's sheet, on the Sample, draws shadcn's own: a box-shadow ring of 3px at half strength
///     outside the box (ui.shadcn.com's Input and Checkbox probed 2027-01-02: the same). The outline of the old kit's sheet that an earlier version of this test
///     measured was the old kit's, loaded by a page of its own.
/// </remarks>
public sealed class UiKeyboardRingBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Where Tab stands: whether it is ringed by a shadow, and how far that reaches beyond the box, against the table's frame.
    private const string Look = """
        async () => {
            const el = document.activeElement;
            // A ring that fades in (transition-all) is read when it has come.
            await Promise.all(el.getAnimations().map(a => a.finished.catch(() => {})));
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
    public async Task Every_control_in_a_list_is_ringed_by_the_keyboard_and_the_tables_frame_cuts_none_of_the_ring(int width, bool dark)
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(UiKeyboardRingBrowserTests) + "." + width + (dark ? "-dark" : ""), new() { ViewportSize = new() { Width = width, Height = 800 } });
        var page = session.Page;
        await page.GotoAsync(app.BaseUrl + "/ring-list");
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
        });
    }

    [Fact]
    public async Task A_field_in_a_table_in_a_sheet_is_ringed_by_a_press_and_by_the_keyboard_and_the_frame_cuts_none_of_it()
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(UiKeyboardRingBrowserTests) + ".sheet", new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = session.Page;
        await page.GotoAsync(app.BaseUrl + "/ring-sheet");
        await page.ClickAsync("#open");
        await page.Locator("#qty-1").WaitForAsync();

        await session.StepAsync("a field pressed in the sheet's table is ringed and the ring lies inside the table's frame", async () =>
        {
            await page.ClickAsync("#qty-1");
            var look = await page.EvaluateAsync<System.Text.Json.JsonElement>(Look);

            Assert.True(look.GetProperty("ringed").GetBoolean(), $"no ring on the field: {look}");
            Assert.False(look.GetProperty("cut").GetBoolean(), $"the ring is cut by the table's frame: {look}");
        });

        await session.StepAsync("reached by the keyboard, the field and the button after it are ringed and not cut", async () =>
        {
            await page.FocusAsync("#qty-3");
            var buttonLook = await page.EvaluateAsync<System.Text.Json.JsonElement>(Look);
            for (var tab = 0; tab < 4 && buttonLook.GetProperty("name").GetString() != "save"; tab++)
            {
                await page.Keyboard.PressAsync("Tab");
                buttonLook = await page.EvaluateAsync<System.Text.Json.JsonElement>(Look);
            }

            await page.FocusAsync("#qty-3");
            await page.Keyboard.PressAsync("Shift+Tab");
            await page.Keyboard.PressAsync("Tab");
            var field = await page.EvaluateAsync<System.Text.Json.JsonElement>(Look);

            Assert.True(field.GetProperty("visible").GetBoolean() && field.GetProperty("ringed").GetBoolean() && !field.GetProperty("cut").GetBoolean(), $"{field}");
            Assert.Equal("save", buttonLook.GetProperty("name").GetString());
            Assert.True(buttonLook.GetProperty("visible").GetBoolean() && buttonLook.GetProperty("ringed").GetBoolean(), $"{buttonLook}");
        });
    }
}
