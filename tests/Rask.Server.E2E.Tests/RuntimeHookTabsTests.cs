using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The hook for a <c>role="tablist"</c>'s arrow keys, in a real browser: one journey over one page, the bundle
///     loading for the tablist alone, the arrows, Home and End, then the keys of a button outside it.
/// </summary>
/// <remarks>
///     Recorded on Flux UI's live tabs page on 2026-10-08, every example: all four arrows move focus AND
///     select, around the ends, and never scroll the page; they pass over the "Add tab" action, which Tab
///     reaches. Home and End go to the first and last tab (WAI-ARIA's tabs pattern, which Flux leaves to the page; owner,
///     2026-11-10). Nothing on the page asks for a hook but the role, so this is also the proof that a tablist alone
///     loads the bundle.
/// </remarks>
public sealed class RuntimeHookTabsTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Keys = "() => window.keys.join(' ')";

    [Fact]
    public async Task A_tablist_alone_loads_the_hooks_and_its_keys_walk_the_tabs_while_a_button_outside_keeps_the_pages()
    {
        await using var session = await HookSession.OpenAsync<TabsHookPage>(playwright, journey: nameof(RuntimeHookTabsTests));
        var page = session.Page;

        // The tag in the first response is RuntimeScriptInjectionTests' to prove; that the browser runs it, once, is this one's.
        await session.StepAsync("a page whose only hooked element is a tablist loads the bundle once", async () =>
        {
            await session.HooksLoadedAsync();

            Assert.Equal(1, await session.HookBundleRequestsAsync());
        });

        await session.StepAsync("an arrow focuses and selects the next tab past a disabled one and around the ends", async () =>
        {
            await page.FocusAsync("#one");
            await page.Keyboard.PressAsync("ArrowRight");
            var pastDisabled = await session.FocusAsync();
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=three");
            await page.Keyboard.PressAsync("ArrowDown");
            var wrapped = await session.FocusAsync();
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=one");
            await page.Keyboard.PressAsync("ArrowUp");
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=three");
            await page.Keyboard.PressAsync("ArrowLeft");

            Assert.Equal("three", pastDisabled);
            Assert.Equal("one", wrapped);
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=one");
            Assert.Equal("one", await session.FocusAsync());
            Assert.Equal("true", await page.GetAttributeAsync("#one", "aria-selected"));
            Assert.Equal(0, await page.EvaluateAsync<double>("() => scrollY"));
        });

        await session.StepAsync("Home and End select the first and last tab and an arrow on the action button starts from the selected tab", async () =>
        {
            await page.EvaluateAsync("() => { window.keys = []; document.addEventListener('keydown', e => window.keys.push(e.key + (e.defaultPrevented ? '!' : ''))); }");

            await page.FocusAsync("#one");
            await page.Keyboard.PressAsync("End");
            var afterEnd = await session.FocusAsync();
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=three");
            await page.Keyboard.PressAsync("Home");
            var afterHome = await session.FocusAsync();
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=one");
            await page.Keyboard.PressAsync("Home");
            await page.FocusAsync("#add");
            await page.Keyboard.PressAsync("ArrowRight");

            Assert.Equal("three", afterEnd);
            Assert.Equal("one", afterHome);
            Assert.Equal("three", await session.FocusAsync());
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=three");
            await Expect(page.Locator("#added")).ToHaveTextAsync("added=0");
            Assert.Equal("End! Home! Home! ArrowRight!", await page.EvaluateAsync<string>(Keys));
            Assert.Equal(0, await page.EvaluateAsync<double>("() => scrollY"));
        });

        await session.StepAsync("Home and End on a button outside a tablist stay the page's", async () =>
        {
            await page.EvaluateAsync("() => { window.keys = []; }");

            await page.FocusAsync("#outside");
            await page.Keyboard.PressAsync("End");
            await page.Keyboard.PressAsync("Home");

            Assert.Equal("End Home", await page.EvaluateAsync<string>(Keys));
            // The tab the step before left selected stays selected.
            await Expect(page.Locator("#selected")).ToHaveTextAsync("selected=three");
        });
    }
}

/// <summary>A tablist written by hand, selected in C#: three tabs, the middle one disabled, and an action.</summary>
public sealed partial class TabsHookPage : Component
{
    private string _selected = "one";
    private int _added;

    protected override Component? HeadAssets => Markup.Title["tab hooks"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("selected")[$"selected={_selected}"],
        P.Id("added")[$"added={_added}"],
        Div.Role("tablist")[
            Tab("one", disabled: false),
            Tab("two", disabled: true),
            Tab("three", disabled: false),
            Button.Key("add").Id("add").Type(ButtonType.Button).OnClick(() => _added++)["Add tab"]
        ],
        Button.Id("outside").Type(ButtonType.Button)["Outside"],
        Div.Style("height:3000px")
    ];

    private Component Tab(string name, bool disabled)
    {
        var selected = string.Equals(_selected, name, StringComparison.Ordinal);
        return Button
            .Key(name)
            .Id(name)
            .Role("tab")
            .TabIndex(selected ? 0 : -1)
            .Aria("selected", selected ? "true" : "false")
            .Type(ButtonType.Button)
            .Disabled(disabled)
            .OnClick(() => _selected = name)[name];
    }
}
