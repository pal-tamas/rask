using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The hooks that keep state a render does not have — a group of toasts held by one pointer, the stack's
///     measurements, a checkbox kept across visits and one dropped on navigation — in a real browser. Two journeys:
///     on a desktop the measured cards, toasts held by the pointer and not by focus, the stack's measurements, the
///     persisted checkbox across a reload and the drawer checkbox on navigation; on a phone, toasts held by a tap.
/// </summary>
/// <remarks>
///     Measured on Flux UI's live toast page on 2026-10-07: a toast shown for 1000 ms and hovered for 3000 ms
///     lived 4359 ms after the pointer left (the remainder of its 5000 ms plus the exit animation — it RESUMES,
///     it does not restart); three toasts in a group hovered for 6.7 s were all still there; and a toast whose
///     close button had focus ran out on time (5366 ms), so focus holds nothing there. Its sidebar keeps
///     <c>localStorage["flux-sidebar-collapsed-desktop"]</c>.
/// </remarks>
public sealed class RuntimeHookStateTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task On_a_desktop_toasts_are_held_by_the_pointer_stacks_are_measured_and_checkboxes_keep_or_drop_their_state()
    {
        await using var session = await HookSession.OpenAsync<StateHookPage>(playwright, journey: nameof(RuntimeHookStateTests));
        var page = session.Page;

        await session.StepAsync("cards cut to the front one's height are still measured at their own and all know the front one's", async () =>
        {
            const string read = "() => [...document.querySelectorAll('#deck > div')].map(t => ['height', 'offset', 'front'].map(n => t.style.getPropertyValue('--rask-stack-' + n)).join('/') + '=' + t.offsetHeight).join(' ')";

            var atRest = await page.EvaluateAsync<string>(read);
            await page.EvaluateAsync("() => document.getElementById('deck').insertAdjacentHTML('beforeend', '<div><div><div style=\"height:20px\"></div></div></div>')");
            await page.WaitForFunctionAsync("() => document.querySelectorAll('#deck > div')[2].style.getPropertyValue('--rask-stack-front') === '30px'");

            // Tall (80 with its padding) behind short (50): each says its own height, and the card inside both is
            // cut to the front one's, 50, so both are drawn 60 tall.
            Assert.Equal("80px/50px/50px=60 50px/0px/50px=60", atRest);
            Assert.Equal("80px/80px/30px 50px/30px/30px 30px/0px/30px", System.Text.RegularExpressions.Regex.Replace(await page.EvaluateAsync<string>(read), "=[0-9.]+", string.Empty));
            Assert.False(await page.EvaluateAsync<bool>("() => document.getElementById('deck').hasAttribute('data-rask-measuring')"));
            Assert.False(await page.EvaluateAsync<bool>("() => document.getElementById('deck').hasAttribute('data-rask-settling')"));
        });

        await session.StepAsync("the pointer anywhere over a group holds every toast in it and they run on when it leaves", async () =>
        {
            await page.ClickAsync("#show");
            await Expect(page.Locator("[role=status]")).ToHaveCountAsync(2);
            // Over the group's own padding: on neither toast.
            await page.Mouse.MoveAsync(30, 690);
            await page.WaitForTimeoutAsync(2_000);
            var whileHeld = await page.Locator("[role=status]").CountAsync();
            await page.Mouse.MoveAsync(900, 20);

            Assert.Equal(2, whileHeld);
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=2", new() { Timeout = 3_000 });
        });

        await session.StepAsync("focus inside a toast that only the pointer holds does not stop its countdown", async () =>
        {
            await page.ClickAsync("#show");
            await page.Locator("[role=status] button").First.FocusAsync();
            await page.Mouse.MoveAsync(900, 20);

            // Two more on the count the step before left at two.
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=4", new() { Timeout = 3_000 });
        });

        await session.StepAsync("each toast in a stack knows its place, its height, the height in front of it and the front one's", async () =>
        {
            const string read = "() => [...document.querySelectorAll('[role=status]')].map(t => ['index', 'height', 'offset', 'front'].map(n => t.style.getPropertyValue('--rask-stack-' + n)).join('/')).join(' ')";

            await page.ClickAsync("#show");
            await Expect(page.Locator("[role=status]")).ToHaveCountAsync(2);
            var two = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(30, 690);
            await page.Locator("[role=status] button").Last.ClickAsync();
            await Expect(page.Locator("[role=status]")).ToHaveCountAsync(1);

            // The last child is the front of the stack: index 0, nothing in front of it.
            Assert.Equal("1/40px/60px/60px 0/60px/0px/60px", two);
            Assert.Equal("0/40px/0px/40px", await page.EvaluateAsync<string>(read));
        });

        await session.StepAsync("a persisted checkbox is stored when it changes and comes back as it was left", async () =>
        {
            await page.CheckAsync("#collapsed");
            var stored = await page.EvaluateAsync<string?>("() => localStorage.getItem('test-sidebar-collapsed')");
            await page.ReloadAsync();
            var restored = await page.IsCheckedAsync("#collapsed");
            // A render of the page around it: the server never rendered `checked`, and must not take it back.
            await page.ClickAsync("#show");
            await Expect(page.Locator("[role=status]")).ToHaveCountAsync(2);

            Assert.Equal("true", stored);
            Assert.True(restored, "the box came back unchecked: its stored state was not restored");
            Assert.True(await page.IsCheckedAsync("#collapsed"));
        });

        await session.StepAsync("a drawer checkbox is unchecked when the app navigates to another path and not for a query", async () =>
        {
            await page.CheckAsync("#drawer");
            await page.EvaluateAsync("() => history.replaceState(null, '', '?tab=2')");
            var afterQuery = await page.IsCheckedAsync("#drawer");
            await page.EvaluateAsync("() => history.pushState(null, '', '/elsewhere')");

            Assert.True(afterQuery);
            Assert.False(await page.IsCheckedAsync("#drawer"));
        });

        await session.StepAsync("a drawer checkbox is unchecked by a press on a link to the page already open and not by a fragment", async () =>
        {
            // Back at the page's own address: the step before left the history at another path.
            await page.GotoAsync(session.BaseUrl + "/");
            // Two links the page keeps the click of, as a host that routes them does: one to this page, one within it.
            await page.EvaluateAsync(
                "() => { for (const [id, href] of [['here', location.pathname + location.search], ['within', '#']]) {"
                + " const a = document.createElement('a'); a.id = id; a.href = href; a.textContent = id;"
                + " a.addEventListener('click', e => e.preventDefault()); document.body.append(a); } }");

            await page.CheckAsync("#drawer");
            await page.ClickAsync("#within");
            var afterFragment = await page.IsCheckedAsync("#drawer");
            await page.ClickAsync("#here");

            Assert.True(afterFragment);
            Assert.False(await page.IsCheckedAsync("#drawer"));
        });
    }

    [Fact]
    public async Task On_a_phone_a_tap_on_a_group_holds_every_toast_in_it_until_a_tap_elsewhere()
    {
        await using var session = await HookSession.OpenAsync<StateHookPage>(
            playwright, new() { ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true },
            journey: nameof(RuntimeHookStateTests) + ".Phone");
        var page = session.Page;

        await session.StepAsync("a tap on a group holds every toast in it until a tap elsewhere", async () =>
        {
            await page.TapAsync("#show");
            await Expect(page.Locator("[role=status]")).ToHaveCountAsync(2);

            // Over the group's own padding. A finger's pointerout comes a moment after the tap, and lets nothing go:
            // the browser's mouse stays where the tap was, as on Flux UI's phone.
            await page.Touchscreen.TapAsync(30, 834);
            await page.WaitForTimeoutAsync(2_000);
            var whileHeld = await page.Locator("[role=status]").CountAsync();
            await page.Touchscreen.TapAsync(300, 400);

            Assert.Equal(2, whileHeld);
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=2", new() { Timeout = 3_000 });
        });
    }
}

/// <summary>A group of two toasts the page owns, and two checkboxes it does not.</summary>
public sealed partial class StateHookPage : Component
{
    private const string Html = """
        <input id="collapsed" type="checkbox" data-rask-persist="test-sidebar-collapsed">
        <input id="drawer" type="checkbox" data-rask-uncheck-on-navigate>
        <style>
            #deck > div { padding: 5px 0; }
            #deck > div > div { overflow: hidden; transition: height 0.35s ease; }
            #deck:not([data-rask-measuring]) > div > div { height: var(--rask-stack-front, auto); }
        </style>
        <div id="deck" data-rask-stack style="position:absolute;top:0;right:0;width:100px">
            <div><div><div style="height:70px"></div></div></div>
            <div><div><div style="height:40px"></div></div></div>
        </div>
        """;

    private readonly List<int> _toasts = [];
    private int _dismissed;

    protected override Component? HeadAssets => Markup.Title["state hooks"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("dismissed")[$"dismissed={_dismissed}"],
        Button.Id("show").OnClick(() => _toasts.AddRange([40, 60]))["show"],
        Div[Raw.Value(Html)],
        Div.Id("group")
            .Attributes(("data-rask-dismiss-scope", null), ("data-rask-stack", null))
            .Style("position:fixed;left:0;bottom:0;width:300px;padding:20px")[
            _toasts.Select(height => (Component)Div.Key(height.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Role("status")
                // The same instant, on purpose: the two presses must not race each other's handler ids (#1202).
                .Attributes(("data-rask-dismiss-after", "1000"), ("data-rask-dismiss-hold", "pointer"))
                .Style($"height:{height}px;box-sizing:border-box")[
                Button.Attributes(("data-rask-dismiss", null)).OnClick(() => { _toasts.Remove(height); _dismissed++; })["Dismiss"]
            ]).ToArray()
        ]
    ];
}
