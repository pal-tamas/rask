using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A focused field is ringed in the app's accent, inside its own box (owner, 2026-11-03): an app's quantity field in a
///     table row inside a flyout drew Safari's blue glow, cut in half by the table's scroll frame.
/// </summary>
/// <remarks>
///     One journey over the flyout, opened once: the field pressed, then the field and the button reached by keyboard.
/// </remarks>
public sealed class FocusAccentTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Field = "#qty-1";

    [Fact]
    public async Task A_field_and_a_button_in_a_flyout_are_ringed_in_the_accent_inside_their_own_box_and_the_tables_frame()
    {
        await using var session = await HookSession.OpenAsync<FlyoutLinesPage>(playwright, journey: nameof(FocusAccentTests));
        var page = session.Page;
        await session.HooksLoadedAsync();
        await page.ClickAsync("#open");
        await Expect(page.Locator(Field)).ToBeVisibleAsync();

        await session.StepAsync("a field in a table row in a flyout is ringed in the accent inside its own box", async () =>
        {
            await page.ClickAsync(Field);

            await Expect(page.Locator(Field)).ToBeFocusedAsync();
            var drawn = await page.Locator(Field).EvaluateAsync<string[]>(
                "el => { const s = getComputedStyle(el); const i = document.createElement('i'); i.style.color = 'var(--color-old-accent)'; el.after(i);"
                + " const accent = getComputedStyle(i).color; i.remove(); return [s.outlineStyle, s.borderTopColor === accent ? 'accent' : s.borderTopColor, s.boxShadow.includes('inset') && s.boxShadow.includes(accent) ? 'inset accent' : s.boxShadow]; }");
            Assert.Equal(["none", "accent", "inset accent"], drawn);
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("the ringed field lies wholly inside the table's scroll frame, so nothing of the ring is cut", async () =>
        {
            await page.Keyboard.PressAsync("Tab");
            await page.FocusAsync(Field);

            var inside = await page.Locator(Field).EvaluateAsync<bool>(
                "el => { const f = el.closest('[data-ui-table]').parentElement.getBoundingClientRect(); const b = el.getBoundingClientRect();"
                + " return b.left >= f.left && b.top >= f.top && b.right <= f.right && b.bottom <= f.bottom; }");
            Assert.True(inside);
            Assert.True(await page.Locator(Field).EvaluateAsync<bool>("el => el.matches(':focus-visible')"));
            await Expect(page.Locator(Field)).ToHaveCSSAsync("outline-style", "none");
        });

        await session.StepAsync("a button draws the keyboard ring in the accent", async () =>
        {
            await page.Keyboard.PressAsync("Tab");
            await page.FocusAsync("#save");

            await Expect(page.Locator("#save")).ToHaveCSSAsync("outline-style", "solid");
            await Expect(page.Locator("#save")).ToHaveCSSAsync("outline-offset", "-2px");
        });
    }
}

/// <summary>An app's shape: a flyout holding a table whose first column is a field, at the scroll frame's very edge.</summary>
public sealed partial class FlyoutLinesPage : Component
{
    private bool _open;

    protected override Component? HeadAssets => [Markup.Title["a field in a table in a flyout"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override Component? Render() =>
    [
        Button.Id("open").OnClick(() => _open = true)["open"],
        Ui.Dialog.Name("lines").Flyout().Open(_open).OnClose(() => _open = false)[
            Ui.Table[
                Ui.TableColumns[Ui.TableColumn["Mennyiség"], Ui.TableColumn["Polc"]],
                Ui.TableRows[new[] { 1, 2, 3 }.Select(id => Ui.TableRow.Key(id)[
                    Ui.TableCell[Ui.Input.Value((id * 10).ToString(System.Globalization.CultureInfo.InvariantCulture)).Id("qty-" + id)],
                    Ui.TableCell["Polc " + id]
                ])]
            ],
            Ui.Button.Id("save")["Mentés"]
        ]
    ];
}
