using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every row of a list has a menu of forty-three actions in three groups, taller than a phone. shadcn's own dropdown menu (probed on
///     ui.shadcn.com at 390 x 664, its demo opened with the trigger at the top, the middle and the bottom of the viewport) holds its content to
///     the room there is (its max-height was 567, 319 and 406 px) and scrolls inside it (overflow-y auto), and the arrow keys keep the focused row in
///     the menu's box.
/// </summary>
public sealed class UiTallMenuBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Read = """
        () => {
            const menu = [...document.querySelectorAll('[role=menu]')].find(m => m.checkVisibility());
            const box = menu.getBoundingClientRect();
            return JSON.stringify({ top: box.top, bottom: box.bottom, height: box.height, scrollable: menu.scrollHeight > menu.clientHeight, overflowY: getComputedStyle(menu).overflowY });
        }
        """;

    private const string Inside = """
        () => {
            const menu = [...document.querySelectorAll('[role=menu]')].find(m => m.checkVisibility());
            const box = menu.getBoundingClientRect();
            const row = document.activeElement.getBoundingClientRect();
            return row.top >= box.top - 1 && row.bottom <= box.bottom + 1;
        }
        """;

    [Theory]
    [InlineData("top", 40)]
    [InlineData("middle", 330)]
    [InlineData("bottom", 620)]
    public async Task A_menu_taller_than_the_room_is_held_to_the_room_scrolls_inside_and_keeps_the_focused_row_in_sight(string where, int at)
    {
        await using var session = await HookSession.OpenAsync<TallMenusPage>(playwright, new() { ViewportSize = new() { Width = 390, Height = 664 }, HasTouch = true, IsMobile = true }, journey: nameof(UiTallMenuBrowserTests) + "." + where);
        var page = session.Page;
        await session.HooksLoadedAsync();
        var trigger = page.Locator("#menu-12");

        await session.StepAsync($"opened with its trigger at {where} of the viewport", async () =>
        {
            await trigger.EvaluateAsync("(el, at) => window.scrollBy(0, el.getBoundingClientRect().top - at)", at);
            await page.WaitForTimeoutAsync(300);
            await trigger.ClickAsync();
            await page.WaitForFunctionAsync("() => [...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
            await page.WaitForTimeoutAsync(400);

            var box = System.Text.Json.JsonDocument.Parse(await page.EvaluateAsync<string>(Read)).RootElement;
            Assert.True(box.GetProperty("top").GetDouble() >= 0, "the menu starts above the viewport: " + box);
            Assert.True(box.GetProperty("bottom").GetDouble() <= 664, "the menu ends below the viewport: " + box);
            Assert.True(box.GetProperty("scrollable").GetBoolean(), "the menu does not scroll inside: " + box);
            Assert.Equal("auto", box.GetProperty("overflowY").GetString());
        });

        await session.StepAsync("every row the arrow keys reach is in the menu's box", async () =>
        {
            await page.Keyboard.PressAsync("ArrowDown");
            for (var row = 0; row < 43; row++)
            {
                Assert.True(await page.EvaluateAsync<bool>(Inside), $"row {row} is out of the menu's box");
                await page.Keyboard.PressAsync("ArrowDown");
                await page.WaitForTimeoutAsync(60);
            }
        });
    }
}

/// <summary>Twenty-four rows, each with a menu of forty-three actions in three groups.</summary>
public sealed partial class TallMenusPage : Component
{
    protected override Component? HeadAssets => [Markup.Title["tall menus"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Class("p-4")[Enumerable.Range(1, 24).Select(id => Div.Key(id).Class("flex h-12 items-center justify-between")[
            Span["Row " + id],
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Outline.Id("menu-" + id)["⋯"]],
                Ui.DropdownMenuContent[
                    Ui.DropdownMenuGroup[Ui.DropdownMenuLabel["Download"], Enumerable.Range(1, 30).Select(i => Ui.DropdownMenuItem.Key("ask" + i)["Query " + i])],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[Ui.DropdownMenuLabel["Upload"], Enumerable.Range(1, 4).Select(i => Ui.DropdownMenuItem.Key("tell" + i)["Upload " + i])],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuItem["Stop"],
                    Ui.DropdownMenuItem["Cancel"],
                    Ui.DropdownMenuItem["Retry"]
                ]
            ]
        ])];
}
