using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The behaviour hooks are a bundle of their own that a page loads when it first asks for one: never on a
///     page that asks for none, once on a page that does, and without losing what a reader did while it was on
///     its way.
/// </summary>
/// <remarks>
///     <para>
///         Three ways a hooked attribute reaches a page, and one request for each: it was in the first response
///         (the server writes the bundle's tag after the runtime's, so the two run back to back), it arrived in a
///         render, or it arrived with a navigation.
///     </para>
///     <para>
///         The late cases hold the bundle back on purpose (<see cref="HoldBundleAsync" />), because on loopback it
///         arrives before a test can do anything: what is proven is what a reader on a slow line gets.
///     </para>
///     <para>
///         Four journeys, one per page and way of loading it: <see cref="LazyHookPage" /> as it comes, the same with
///         the bundle held back, <see cref="ModalAtLoadPage" /> watched from before its first script, and
///         <see cref="OtpAtLoadPage" />. In the first two, each step after the first starts from a document of its
///         own (<see cref="FreshAsync" />). That the first response names the bundle, and how the bundle is served, are
///         the server's alone: <c>HookBundleEndpointTests</c> in Rask.Server.Tests.
///     </para>
/// </remarks>
public sealed class RuntimeHookLoadingTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string HoldMs = "700";

    [Fact]
    public async Task The_bundle_is_never_requested_without_a_hook_and_once_for_one_a_render_or_a_navigation_brings()
    {
        await using var session = await HookSession.OpenAsync<LazyHookPage>(playwright, journey: nameof(RuntimeHookLoadingTests));
        var page = session.Page;

        await session.StepAsync("a page that asks for no hook never requests the hooks bundle", async () =>
        {
            await page.ClickAsync("#count");
            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
            await page.WaitForTimeoutAsync(300);

            Assert.Equal(0, await session.HookBundleRequestsAsync());
            Assert.Equal(0, await page.Locator("script[data-rask-hooks]").CountAsync());
        });

        await session.StepAsync("a hooked attribute that arrives in a render loads the bundle exactly once", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#show-tip");
            await session.HooksLoadedAsync();
            await page.ClickAsync("#show-otp");
            await Expect(page.Locator("#otp")).ToBeVisibleAsync();
            await page.HoverAsync("#tip-trigger");

            Assert.True(await session.ShownAsync("#bubble"));
            Assert.Equal(1, await session.HookBundleRequestsAsync());
            Assert.Equal(1, await page.Locator("script[data-rask-hooks]").CountAsync());
        });

        await session.StepAsync("a hooked attribute that arrives with a navigation loads the bundle exactly once", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#go");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/hooked");
            await session.HooksLoadedAsync();
            await page.ClickAsync("#back");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
            await page.ClickAsync("#go");
            await Expect(page.Locator("#routed-trigger")).ToBeVisibleAsync();
            await page.HoverAsync("#routed-trigger");

            Assert.True(await session.ShownAsync("#routed-bubble"));
            Assert.Equal(1, await session.HookBundleRequestsAsync());
        });
    }

    // The route that holds the bundle back also keeps the browser's cache out of it, so every step's page fetches it.
    [Fact]
    public async Task What_a_reader_did_while_the_bundle_was_on_its_way_is_what_the_hooks_find_when_it_arrives()
    {
        await using var session = await HookSession.OpenAsync<LazyHookPage>(
            playwright, beforeLoad: HoldBundleAsync, journey: nameof(RuntimeHookLoadingTests) + ".Held");
        var page = session.Page;

        await session.StepAsync("a tooltip hovered before its hook has arrived shows when it does", async () =>
        {
            await page.ClickAsync("#show-tip");
            await page.HoverAsync("#tip-trigger");
            var whileOnItsWay = await session.ShownAsync("#bubble");
            await session.HooksLoadedAsync();

            Assert.False(whileOnItsWay);
            Assert.True(await session.ShownAsync("#bubble"));
            Assert.Equal("true", await page.GetAttributeAsync("#tip-trigger", "aria-expanded"));
        });

        await session.StepAsync("a tooltip the pointer left before its hook arrived stays hidden", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#show-tip");
            await page.HoverAsync("#tip-trigger");
            await page.Mouse.MoveAsync(900, 600);
            await session.HooksLoadedAsync();

            Assert.False(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("a dialog that a render opens on a page with no hooks becomes a modal when the bundle arrives", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#show-dialog");
            await session.HooksLoadedAsync();

            Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('#late-dialog').matches(':modal')"));
            Assert.Equal(1, await session.HookBundleRequestsAsync());
        });

        // Last: the slowed processor stays with the page for the rest of the journey.
        await session.StepAsync("the first character typed into a code before its hook arrived is kept and moves on under a slow cpu", async () =>
        {
            await FreshAsync(session);
            var cdp = await page.Context.NewCDPSessionAsync(page);
            await cdp.SendAsync("Emulation.setCPUThrottlingRate", new Dictionary<string, object> { ["rate"] = 8 });

            await page.ClickAsync("#show-otp");
            await page.Locator("#otp input[aria-label='1 of 3']").FocusAsync();
            await page.Keyboard.TypeAsync("1");
            await session.HooksLoadedAsync();
            await page.Keyboard.TypeAsync("23");

            await Expect(page.Locator("#code")).ToHaveTextAsync("code=123", new() { Timeout = 15_000 });
            Assert.Equal("1|2|3", await page.EvaluateAsync<string>("() => [...document.querySelectorAll('#otp input:not([type=hidden])')].map(c => c.value).join('|')"));
        });
    }

    // One document throughout: the second step goes on from where the first left the page.
    [Fact]
    public async Task A_page_rendered_with_a_hooked_attribute_runs_the_bundle_before_it_is_read_and_keeps_it_through_renders()
    {
        await using var session = await HookSession.OpenAsync<ModalAtLoadPage>(
            playwright, beforeLoad: RecordAtPageReadAsync, journey: nameof(RuntimeHookLoadingTests) + ".AtLoad");
        var page = session.Page;

        await session.StepAsync("a dialog rendered open is a modal by the time the page has been read, and the bundle was asked for once", async () =>
        {
            await page.WaitForFunctionAsync("() => window.__atFirstFrame");
            var atPageRead = await page.EvaluateAsync<string>("() => window.__atPageRead");
            var atFirstFrame = await page.EvaluateAsync<string>("() => window.__atFirstFrame");

            // Both scripts are in the response and block the parser, so by DOMContentLoaded the hook has run.
            Assert.Equal("modal=true checked=true", atPageRead);
            // The frame after is on screen with it. (A frame painted BEFORE the scripts arrived cannot be ruled
            // out on a slow line; it could not when the hooks were part of the runtime either.)
            Assert.Equal("modal=true checked=true", atFirstFrame);
            Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('#dialog').hasAttribute('data-open')"));
            await session.HooksLoadedAsync();
            Assert.Equal(1, await session.HookBundleRequestsAsync());
            Assert.Equal(1, await page.Locator("script[data-rask-hooks]").CountAsync());
        });

        await session.StepAsync("a render after the bundle ran neither removes its tag nor asks for it again", async () =>
        {
            await page.ClickAsync("#close");
            await Expect(page.Locator("#dialog")).ToBeHiddenAsync();
            await page.ClickAsync("#count");
            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
            await page.ClickAsync("#count");
            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=2");

            Assert.Equal(1, await page.Locator("script[data-rask-hooks]").CountAsync());
            Assert.Equal(1, await session.HookBundleRequestsAsync());
        });
    }

    [Fact]
    public async Task The_first_character_typed_into_a_code_that_was_on_the_page_at_load_moves_on_under_a_slow_cpu()
    {
        await using var session = await HookSession.OpenAsync<OtpAtLoadPage>(playwright, journey: nameof(RuntimeHookLoadingTests) + ".OtpAtLoad");
        var page = session.Page;

        await session.StepAsync("three characters typed under a slow cpu land in three cells and the page hears them", async () =>
        {
            var cdp = await page.Context.NewCDPSessionAsync(page);
            await cdp.SendAsync("Emulation.setCPUThrottlingRate", new Dictionary<string, object> { ["rate"] = 8 });

            await page.Locator("#otp input[aria-label='1 of 3']").FocusAsync();
            await page.Keyboard.TypeAsync("123");

            await Expect(page.Locator("#code")).ToHaveTextAsync("code=123", new() { Timeout = 15_000 });
            Assert.Equal("3 of 3", await page.EvaluateAsync<string>("() => document.activeElement.getAttribute('aria-label')"));
            Assert.Equal(1, await session.HookBundleRequestsAsync());
        });
    }

    // A document of its own for the next step: about:blank first, so nothing the last step left on `window` reaches
    // it, and the pointer back at the corner where a new page has it.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.Mouse.MoveAsync(0, 0);
        await session.Page.GotoAsync("about:blank");
        await session.Page.GotoAsync(session.BaseUrl + "/");
    }

    // The bundle, a slow line's worth late.
    private static Task HoldBundleAsync(IPage page) =>
        page.RouteAsync("**/rask/rask-hooks.js*", async route =>
        {
            await Task.Delay(int.Parse(HoldMs, System.Globalization.CultureInfo.InvariantCulture));
            await route.ContinueAsync();
        });

    // What the page looked like when the parser finished, and in the first frame after that. localStorage is
    // per origin and the origin is a fresh port, so the key is written before any script of the page runs.
    private static Task RecordAtPageReadAsync(IPage page) =>
        page.AddInitScriptAsync("""
            localStorage.setItem('test-lazy-collapsed', 'true');
            const look = () => 'modal=' + !!document.querySelector('#dialog:modal') + ' checked=' + document.querySelector('#collapsed').checked;
            document.addEventListener('DOMContentLoaded', () => {
                window.__atPageRead = look();
                requestAnimationFrame(() => { window.__atFirstFrame = look(); });
            });
            """);
}

/// <summary>A page with no hooked attribute until a press or a navigation renders one.</summary>
public sealed partial class LazyHookPage(RouteState route) : Component
{
    private const string Tip = """
        <span id="tip" data-rask-tooltip="bubble" style="position:fixed;left:20px;top:200px">
          <button id="tip-trigger" type="button" aria-expanded="false" aria-controls="bubble">?</button>
          <div id="bubble" popover="manual" role="tooltip" style="position:fixed;left:20px;top:240px">Help</div>
        </span>
        """;

    private const string RoutedTip = """
        <span data-rask-tooltip="routed-bubble" style="position:fixed;left:20px;top:200px">
          <button id="routed-trigger" type="button">?</button>
          <div id="routed-bubble" popover="manual" role="tooltip" style="position:fixed;left:20px;top:240px">Help</div>
        </span>
        """;

    private int _count;
    private bool _tip;
    private bool _otp;
    private bool _dialog;
    private string _code = string.Empty;

    protected override Component? HeadAssets => Markup.Title["lazy hooks"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("counted")[$"count={_count}"],
        P.Id("path")[$"path={route.Path}"],
        P.Id("code")[$"code={_code}"],
        Button.Id("count").OnClick(() => _count++)["count"],
        Button.Id("show-tip").OnClick(() => _tip = true)["tip"],
        Button.Id("show-otp").OnClick(() => _otp = true)["otp"],
        Button.Id("show-dialog").OnClick(() => _dialog = true)["dialog"],
        A.Id("go").Href("/hooked")["go"],
        A.Id("back").Href("/")["back"],
        Div.Id("tip-slot")[_tip ? Raw.Value(Tip) : null],
        Div.Id("routed-slot")[string.Equals(route.Path, "/hooked", StringComparison.Ordinal) ? Raw.Value(RoutedTip) : null],
        Div.Id("otp-slot")[
            _otp
                ? Div.Id("otp").Data("rask-otp", "numeric")[
                    Input.Value(_code).Type(InputType.Hidden).OnInput(v => _code = v ?? string.Empty),
                    Input.Of<string>().AriaLabel("1 of 3"),
                    Input.Of<string>().AriaLabel("2 of 3"),
                    Input.Of<string>().AriaLabel("3 of 3")
                ]
                : null
        ],
        Div.Id("dialog-slot")[
            _dialog ? Dialog.Id("late-dialog").Attributes(("data-rask-modal-open", "true"))["Late"] : null
        ]
    ];
}

/// <summary>A page whose first response already has a dialog to open and a checkbox to restore.</summary>
public sealed partial class ModalAtLoadPage : Component
{
    private int _count;
    private bool _open = true;

    protected override Component? HeadAssets => Markup.Title["hooks at load"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("counted")[$"count={_count}"],
        Button.Id("count").OnClick(() => _count++)["count"],
        Div[Raw.Value("""<input id="collapsed" type="checkbox" data-rask-persist="test-lazy-collapsed">""")],
        Dialog.Id("dialog").Attributes(("data-rask-modal-open", _open ? "true" : "false"))[
            Button.Id("close").OnClick(() => _open = false)["Close"]
        ]
    ];
}

/// <summary>A page whose first response already has a one-time code.</summary>
public sealed partial class OtpAtLoadPage : Component
{
    private string _code = string.Empty;

    protected override Component? HeadAssets => Markup.Title["code at load"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("code")[$"code={_code}"],
        Div.Id("otp").Data("rask-otp", "numeric")[
            Input.Value(_code).Type(InputType.Hidden).OnInput(v => _code = v ?? string.Empty),
            Input.Of<string>().AriaLabel("1 of 3"),
            Input.Of<string>().AriaLabel("2 of 3"),
            Input.Of<string>().AriaLabel("3 of 3")
        ]
    ];
}
