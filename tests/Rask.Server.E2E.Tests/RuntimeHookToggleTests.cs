using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A popover toggled from an element that is not a button, and <c>aria-expanded</c> kept true to every
///     popover, in a real browser: one journey over one page, the toggle by pointer, the ways a manual popover
///     closes, an auto popover's toggle, a field inside a toggle, the invokers' <c>aria-expanded</c>, the
///     <c>data-open</c> marks through a render, and last the toggle's keys.
/// </summary>
/// <remarks>
///     Measured on Flux UI's live tooltip page on 2026-10-07, on its <c>toggleable</c> tooltip (a
///     <c>popover="manual"</c>): hovering for 700 ms does nothing; a click opens it and the pointer leaving
///     does not close it; a second click closes it; Enter and Space toggle it; Escape, a press outside and Tab
///     away close it; a click inside the bubble leaves it open. Its trigger carries <c>aria-expanded</c>,
///     "false" at rest and "true" while it shows.
/// </remarks>
public sealed class RuntimeHookToggleTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Toggles_open_and_close_their_popovers_by_pointer_and_key_and_mark_what_names_them()
    {
        await using var session = await HookSession.OpenAsync<ToggleHookPage>(playwright, journey: nameof(RuntimeHookToggleTests));
        var page = session.Page;

        await session.StepAsync("a click on a toggle opens its popover and the next closes it while hovering does neither", async () =>
        {
            await page.HoverAsync("#trigger");
            await page.WaitForTimeoutAsync(700);
            var hovered = await session.ShownAsync("#tip");
            await page.ClickAsync("#trigger");
            var clicked = await session.ShownAsync("#tip");
            await page.Mouse.MoveAsync(900, 600);
            var pointerAway = await session.ShownAsync("#tip");
            await page.ClickAsync("#trigger");

            Assert.False(hovered);
            Assert.True(clicked);
            Assert.True(pointerAway);
            Assert.False(await session.ShownAsync("#tip"));
        });

        await session.StepAsync("Escape, a press outside and Tab away close a manual popover and a press inside it does not", async () =>
        {
            await page.ClickAsync("#trigger");
            await page.ClickAsync("#inside");
            var afterPressInside = await session.ShownAsync("#tip");
            await page.Keyboard.PressAsync("Escape");
            var afterEscape = await session.ShownAsync("#tip");
            await page.ClickAsync("#trigger");
            await page.Mouse.ClickAsync(900, 600);
            var afterPressOutside = await session.ShownAsync("#tip");
            await page.ClickAsync("#trigger");
            await page.FocusAsync("#trigger");
            await page.Keyboard.PressAsync("Shift+Tab");

            Assert.True(afterPressInside);
            Assert.False(afterEscape);
            Assert.False(afterPressOutside);
            Assert.False(await session.ShownAsync("#tip"));
        });

        await session.StepAsync("a click on the toggle of an open auto popover closes it rather than opening it again", async () =>
        {
            await page.ClickAsync("#auto-trigger");
            var opened = await session.ShownAsync("#auto");
            await page.ClickAsync("#auto-trigger");

            Assert.True(opened);
            Assert.False(await session.ShownAsync("#auto"));
        });

        await session.StepAsync("a press in a field inside a toggle puts the caret there and one beside the field toggles", async () =>
        {
            await page.ClickAsync("#typed-part");
            var afterField = await session.ShownAsync("#auto");
            var focused = await page.EvaluateAsync<string>("() => document.activeElement.id");
            await page.ClickAsync("#typed-room");

            // Flux's typed date trigger: the fields are inside what opens the calendar, and do not open it.
            Assert.False(afterField);
            Assert.Equal("typed-part", focused);
            Assert.True(await session.ShownAsync("#auto"));
            await page.EvaluateAsync("() => document.getElementById('auto').hidePopover()");
        });

        await session.StepAsync("every invoker that carries aria-expanded follows its popover and one that does not never gains it", async () =>
        {
            await page.ClickAsync("#native");
            await Expect(page.Locator("#native")).ToHaveAttributeAsync("aria-expanded", "true");
            await Expect(page.Locator("#command")).ToHaveAttributeAsync("aria-expanded", "true");
            var bareWhileOpen = await page.GetAttributeAsync("#bare", "aria-expanded");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#native")).ToHaveAttributeAsync("aria-expanded", "false");
            await page.ClickAsync("#trigger");

            Assert.Null(bareWhileOpen);
            await Expect(page.Locator("#trigger")).ToHaveAttributeAsync("aria-expanded", "true");
            await Expect(page.Locator("#command")).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await session.StepAsync("a popover that asks says data-open in the task that opens it and one that does not never gains it", async () =>
        {
            // One task: what is read between the two calls is what the first frame of the open panel is drawn with.
            var marks = await page.EvaluateAsync<bool[]>(
                """
                () => {
                    const panel = document.querySelector('#marked');
                    panel.showPopover();
                    const whileOpen = panel.hasAttribute('data-open');
                    panel.hidePopover();
                    return [whileOpen, panel.hasAttribute('data-open')];
                }
                """);
            await page.ClickAsync("#marked-trigger");
            await Expect(page.Locator("#marked")).ToHaveAttributeAsync("data-open", "");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#marked")).Not.ToHaveAttributeAsync("data-open", "");
            await page.ClickAsync("#native");
            await Expect(page.Locator("#native")).ToHaveAttributeAsync("aria-expanded", "true");

            Assert.Equal([true, false], marks);
            Assert.Null(await page.GetAttributeAsync("#panel", "data-open"));
        });

        await session.StepAsync("what names a popover says data-open while it shows and keeps it through a render", async () =>
        {
            // One task again: the wrapper and the trigger are marked before the open panel's first frame.
            var marks = await page.EvaluateAsync<bool[]>(
                """
                () => {
                    const [wrap, trigger, panel] = ['#named-wrap', '#named-trigger', '#named'].map(s => document.querySelector(s));
                    panel.showPopover();
                    const whileOpen = [wrap.hasAttribute('data-open'), trigger.hasAttribute('data-open'), panel.hasAttribute('data-open')];
                    panel.hidePopover();
                    return [...whileOpen, wrap.hasAttribute('data-open'), trigger.hasAttribute('data-open')];
                }
                """);
            await page.ClickAsync("#named-trigger");
            await Expect(page.Locator("#named-wrap")).ToHaveAttributeAsync("data-open", "");
            // A render of the page around it: neither element carries the mark in what the server draws.
            await page.EvaluateAsync("() => document.getElementById('again').click()");
            await Expect(page.Locator("#again")).ToHaveTextAsync("drawn 1");

            Assert.Equal([true, true, false, false, false], marks);
            Assert.Equal(string.Empty, await page.GetAttributeAsync("#named-wrap", "data-open"));
            Assert.Equal(string.Empty, await page.GetAttributeAsync("#named-trigger", "data-open"));
            Assert.Null(await page.GetAttributeAsync("#marked", "data-open"));
            await page.EvaluateAsync("() => document.getElementById('named').hidePopover()");
        });

        await session.StepAsync("Enter and Space on a focused toggle do what a click does and Space does not scroll the page", async () =>
        {
            // The named pair sits under the tall spacer, and pressing its trigger scrolled down to it; the tip starts shut.
            await page.EvaluateAsync("() => { scrollTo(0, 0); const tip = document.getElementById('tip'); if (tip.matches(':popover-open')) tip.hidePopover(); }");

            await page.FocusAsync("#trigger");
            await page.Keyboard.PressAsync("Enter");
            var afterEnter = await session.ShownAsync("#tip");
            await page.Keyboard.PressAsync("Enter");
            var afterSecondEnter = await session.ShownAsync("#tip");
            await page.Keyboard.PressAsync("Space");

            Assert.True(afterEnter);
            Assert.False(afterSecondEnter);
            Assert.True(await session.ShownAsync("#tip"));
            Assert.Equal(0, await page.EvaluateAsync<double>("() => scrollY"));
        });
    }
}

/// <summary>Popovers and the elements that open them, written out by hand.</summary>
public sealed partial class ToggleHookPage : Component
{
    private const string Html = """
        <button id="before" type="button">before</button>
        <span id="trigger" role="button" tabindex="0" aria-expanded="false" data-rask-toggle="tip">?</span>
        <div id="tip" popover="manual" style="inset:auto;top:100px;left:100px">Help <button id="inside" type="button">more</button></div>
        <span id="auto-trigger" tabindex="0" aria-expanded="false" data-rask-toggle="auto">auto</span>
        <div id="auto" popover style="inset:auto;top:200px;left:100px">Auto</div>
        <div id="typed" data-rask-toggle="auto" style="display:flex;width:300px"><input id="typed-part" size="2"><span id="typed-room" style="flex:1;height:20px"></span></div>
        <button id="native" type="button" popovertarget="panel" aria-expanded="false">native</button>
        <button id="bare" type="button" popovertarget="panel">bare</button>
        <button id="command" type="button" commandfor="panel" command="toggle-popover" aria-expanded="false">command</button>
        <div id="panel" popover style="inset:auto;top:300px;left:100px">Panel</div>
        <button id="marked-trigger" type="button" popovertarget="marked">marked</button>
        <div id="marked" popover data-rask-open-mark style="inset:auto;top:400px;left:100px">Marked</div>
        <div style="height:3000px"></div>
        """;

    protected override Component? HeadAssets => Markup.Title["toggle hooks"];

    protected override string? HtmlLang => "en";

    private int _drawn;

    // The named pair is drawn by the page, and differently each time, so a render does rewrite both elements.
    protected override Component? Render() => Div[
        Raw.Value(Html),
        Button.Id("again").OnClick(() => _drawn++)[$"drawn {_drawn}"],
        Div.Id("named-wrap").Class("drawn-" + _drawn).Data("rask-open-mark", "named")[
            Button.Id("named-trigger").Class("drawn-" + _drawn).Data("rask-open-mark", "named").Attributes(("popovertarget", "named"))["named"],
            Div.Id("named").Popover(Popover.Auto).Style("inset:auto;top:500px;left:100px")["Named"]
        ]
    ];
}
