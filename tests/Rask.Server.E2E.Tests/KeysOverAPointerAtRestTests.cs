using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A list, a palette and a menu used by the keys while the mouse lies where it was left. The browser says <c>mouseover</c> of whatever a layout
///     puts under a pointer nobody touches; the row it names is not one the reader pointed at (rask-came.ts).
/// </summary>
public sealed class KeysOverAPointerAtRestTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Every row and command the browser said the pointer is over, in turn.
    private const string Overs = """
        window.overs = [];
        addEventListener('mouseover', e => { const row = e.target.closest('[role=option],[role=menuitem]'); if (row) window.overs.push(row.textContent.trim()); }, true);
        """;

    private const string Lit = "[role=option][data-active]";

    [Fact]
    public async Task A_letter_and_Enter_choose_in_a_select_that_opened_under_a_mouse_moved_before_the_page_was_ready()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open();
        var page = journey.Page;
        var moved = new TaskCompletionSource();
        await page.RouteAsync(new Regex(@"/rask-hooks"), async route =>
        {
            await moved.Task;
            await route.ContinueAsync();
        });

        var load = page.GotoAsync(app.BaseUrl + "/view/select-demo");
        var select = page.GetByRole(AriaRole.Combobox);
        var box = (await select.BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + 40, box.Y + box.Height + 74); // the second row will be there
        moved.SetResult();
        await load;

        await journey.StepAsync("the browser says the mouse is over a row, and the first one stays lit", async () =>
        {
            await select.FocusAsync();
            await page.Keyboard.PressAsync("ArrowDown");
            await page.WaitForFunctionAsync("() => window.overs.at(-1) === 'Banana'");

            await Expect(page.Locator(Lit)).ToHaveTextAsync("Apple");
        });

        await journey.StepAsync("a letter and Enter", async () =>
        {
            await page.Keyboard.PressAsync("b");
            await page.Keyboard.PressAsync("Enter");

            await Expect(select).ToHaveTextAsync("Banana");
        });
    }

    [Fact]
    public async Task A_command_that_typing_moved_under_the_mouse_is_not_the_one_Enter_runs()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open();
        var page = journey.Page;
        await page.GotoAsync(app.BaseUrl + "/view/command-demo");
        await page.GetByRole(AriaRole.Option, new() { Name = "Profile" }).HoverAsync();
        await Expect(page.Locator(Lit)).ToContainTextAsync("Profile");

        await page.GetByRole(AriaRole.Combobox).FocusAsync();
        await page.Keyboard.TypeAsync("i"); // two of the first three go, and the last one moves up to where the mouse is
        await page.WaitForFunctionAsync("() => window.overs.at(-1).startsWith('Settings')");

        await Expect(page.Locator(Lit)).ToHaveTextAsync("Search Emoji");
    }

    [Fact]
    public async Task The_arrows_of_a_menu_go_on_from_their_own_row_and_not_from_the_one_that_opened_under_the_mouse()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open();
        var page = journey.Page;
        await page.GotoAsync(app.BaseUrl + "/view/dropdown-menu-basic");
        var button = page.Locator("[aria-haspopup=menu]").First;
        var rows = page.GetByRole(AriaRole.Menuitem);
        await button.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(rows.Nth(0)).ToBeFocusedAsync();
        await rows.Nth(2).EvaluateAsync("row => Promise.all(row.closest('[popover]').getAnimations({ subtree: true }).map(one => one.finished))");
        var third = (await rows.Nth(2).BoundingBoxAsync())!;
        await page.Keyboard.PressAsync("Escape");
        await Expect(rows.Nth(0)).ToBeHiddenAsync();
        await page.Mouse.MoveAsync(third.X + third.Width / 2, third.Y + third.Height / 2);
        await page.EvaluateAsync("() => window.overs.length = 0");

        await button.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await page.WaitForFunctionAsync("() => window.overs.length > 0");
        await page.Keyboard.PressAsync("ArrowDown");

        await Expect(rows.Nth(1)).ToBeFocusedAsync();
    }

    private async Task<Journey> Open()
    {
        var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(KeysOverAPointerAtRestTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        await journey.Page.AddInitScriptAsync(Overs);
        return journey;
    }
}
