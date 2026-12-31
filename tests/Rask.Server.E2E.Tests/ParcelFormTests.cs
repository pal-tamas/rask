using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The new kit's one journey (tests/Rask.Ui.Sample): a form in a sheet over its list, walked by the names a screen reader
///     hears — refused, a town found by typing, a day picked, asked before it is left, saved, and the row deleted.
/// </summary>
public sealed class ParcelFormTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_form_in_a_sheet_is_refused_corrected_kept_and_saved_and_its_row_deleted()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(ParcelFormTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        var sheet = page.GetByRole(AriaRole.Dialog, new() { Name = "Change sender" });
        var name = sheet.GetByRole(AriaRole.Textbox, new() { Name = "Name", Exact = true });
        var save = sheet.GetByRole(AriaRole.Button, new() { Name = "Save" });

        await journey.StepAsync("the fields say what they ask", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/senders/3/update");

            await Expect(name).ToBeFocusedAsync(); // and not the box that scrolls around it
            await Expect(name).ToHaveAttributeAsync("aria-required", "true");
            await Expect(sheet.GetByRole(AriaRole.Textbox, new() { Name = "Contract" })).ToHaveAttributeAsync("readonly", "");
        });

        await journey.StepAsync("untouched, Cancel closes it at once", async () =>
        {
            await sheet.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
            await page.WaitForURLAsync("**/senders");
            await Expect(sheet).ToHaveCountAsync(0);

            await page.GotoAsync(app.BaseUrl + "/senders/3/update");
        });

        await journey.StepAsync("a refusal stands under its field and describes it", async () =>
        {
            await name.FillAsync("Szabó Béla");
            await save.ClickAsync();

            var alert = sheet.GetByRole(AriaRole.Alert);
            await Expect(alert).ToContainTextAsync("Another sender");
            await Expect(name).ToHaveAttributeAsync("aria-invalid", "true");
            await Expect(name).ToHaveAttributeAsync("aria-describedby", new Regex(Regex.Escape((await alert.GetAttributeAsync("id"))!)));
        });

        await journey.StepAsync("a town is found by typing and picked by the keys", async () =>
        {
            await name.FillAsync("Szabó Ilona");
            var town = sheet.GetByRole(AriaRole.Combobox, new() { NameRegex = new("^Town") });
            await town.ClickAsync();
            await town.FillAsync("Dunaliget");
            // The list is the search's once the row no search gives has gone.
            await Expect(page.GetByRole(AriaRole.Option).Filter(new() { HasNotText = "Dunaliget" })).ToHaveCountAsync(0);
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("Enter");

            await Expect(town).ToHaveValueAsync(new Regex("^Dunaliget"));
        });

        await journey.StepAsync("a day is typed as a reader writes one, with a calendar beside it", async () =>
        {
            var day = sheet.GetByLabel("Pick-up day");
            await day.FillAsync("20270115");
            await day.PressAsync("Tab");

            await Expect(day).ToHaveAttributeAsync("data-rask-day-typed", "");
            await Expect(day).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"15"));
            await Expect(sheet.GetByRole(AriaRole.Button, new() { Name = "Calendar" })).ToBeVisibleAsync();
        });

        await journey.StepAsync("every way out asks before the typed name is lost, and Stay keeps it", async () =>
        {
            foreach (var way in new[] { "Escape", "Cancel", "Close" })
            {
                await (way is "Escape" ? page.Keyboard.PressAsync(way) : sheet.GetByRole(AriaRole.Button, new() { Name = way, Exact = true }).ClickAsync());
                await page.GetByRole(AriaRole.Alertdialog, new() { Name = "Leave without saving?" }).GetByRole(AriaRole.Button, new() { Name = "Stay" }).ClickAsync();

                await Expect(name).ToHaveValueAsync("Szabó Ilona");
            }
        });

        await journey.StepAsync("Save goes back to the list, which has the new name", async () =>
        {
            await save.ClickAsync();

            await page.WaitForURLAsync("**/senders");
            await Expect(Row(page)).ToBeVisibleAsync();
        });

        await journey.StepAsync("a menu fades where it stood, untouchable, and is gone", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Actions: Szabó Ilona" }).ClickAsync();
            var menu = page.Locator("[role=menu]:popover-open");
            await Expect(menu).ToHaveCountAsync(1);
            var leaving = await menu.EvaluateAsync<string[]>("""
                async menu => {
                    const at = () => { const b = menu.getBoundingClientRect(); return Math.round(b.x + b.width / 2) + ' ' + getComputedStyle(menu).position; };
                    await Promise.all(menu.getAnimations().map(a => a.finished));
                    const before = at();
                    menu.hidePopover();
                    await new Promise(done => requestAnimationFrame(done));
                    const style = getComputedStyle(menu);
                    const during = [style.animationName, style.pointerEvents, style.display === 'none' ? 'gone' : 'drawn', at() === before ? 'in place' : before + ' > ' + at()];
                    await Promise.allSettled(menu.getAnimations().map(a => a.finished));
                    await new Promise(done => requestAnimationFrame(done));
                    return [...during, getComputedStyle(menu).display, String(menu.hasAttribute('data-rask-placed'))];
                }
                """);

            Assert.Equal(["exit", "none", "drawn", "in place", "none", "false"], leaving);
        });

        await journey.StepAsync("a delete asks, and its button deletes", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Actions: Szabó Ilona" }).FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" }).ClickAsync();
            await page.GetByRole(AriaRole.Alertdialog, new() { Name = "Delete this sender?" }).GetByRole(AriaRole.Button, new() { Name = "Delete" }).ClickAsync();

            await Expect(Row(page)).ToHaveCountAsync(0);
        });
    }

    private static ILocator Row(IPage page) => page.GetByRole(AriaRole.Cell, new() { Name = "Szabó Ilona", Exact = true });
}
