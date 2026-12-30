using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A navigation on a live server page, for a reader who cannot see it arrive: focus moves into the new page, its
///     title is announced in the polite live region — Back and Forward included — and the top bar shows, in the app's
///     accent, for an answer slower than 150 ms. One journey: a link, Back and Forward, a fragment, the page the reader
///     is on, a page with nothing to land on, the bar in an accent and in Rask's purple, the bar held still for a reader
///     who asked for less motion, and a link again at a phone's width.
/// </summary>
/// <remarks>
///     The runtime halves are <c>rask-route-focus.ts</c> and <c>rask-progress.ts</c> (RouteFocusTests and
///     ProgressTests on Jint); the WASM host's journey is the site's <c>NavigationAnnouncedWasmTests</c>.
/// </remarks>
public sealed class NavigationAnnouncedTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Announced = "() => document.querySelector('.rask-route-announcer').textContent";

    [Fact]
    public async Task A_reader_who_cannot_see_a_navigation_arrive_is_told_of_it_and_shown_it_waits()
    {
        await using var session = await HookSession.OpenAsync<NavigationAnnouncedApp>(
            playwright, new() { ViewportSize = new() { Width = 1280, Height = 800 } }, path: "/heard/one",
            journey: nameof(NavigationAnnouncedTests));
        var page = session.Page;
        await AnnouncerAsync(page);

        await session.StepAsync(
            "a link focuses the new page's main content and announces its title politely", () => LinkFocusesAndAnnouncesAsync(session));

        await session.StepAsync("Back and Forward announce the page they arrive at", async () =>
        {
            await page.GoBackAsync();
            await Expect(page.Locator("#heading")).ToHaveTextAsync("One");
            await SaysAsync(page, "One | Heard");
            await page.GoForwardAsync();
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Two");

            await SaysAsync(page, "Two | Heard");
        });

        await session.StepAsync("a link to a fragment focuses and shows the element it names", async () =>
        {
            await LoadAsync(session);

            await page.ClickAsync("#to-part");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Two");
            await SaysAsync(page, "Two | Heard");

            await Expect(page.Locator("#part")).ToBeFocusedAsync();
            await Expect(page.Locator("#part")).ToBeInViewportAsync();
        });

        await session.StepAsync("a link to the page the reader is on focuses its main content again", async () =>
        {
            await LoadAsync(session);
            await page.FocusAsync("#press");

            await page.ClickAsync("#to-one");
            await page.WaitForFunctionAsync("() => document.activeElement.id === 'main'");

            Assert.Equal("main", await session.FocusAsync());
        });

        await session.StepAsync("a page with neither main content nor a heading is announced and takes no focus", async () =>
        {
            await LoadAsync(session);

            await page.ClickAsync("#to-bare");
            await Expect(page.Locator("#bare")).ToBeVisibleAsync();
            await SaysAsync(page, "Bare | Heard");

            Assert.Equal("BODY", await session.FocusAsync());
        });

        await session.StepAsync("a slow handler shows the bar in the app's accent until it is answered", async () =>
        {
            await LoadAsync(session);
            await page.EvaluateAsync("() => document.documentElement.style.setProperty('--color-old-accent', 'rgb(1, 2, 3)')");

            var drawn = await SlowPressAsync(page, "backgroundImage");

            await Expect(page.Locator(".rask-pending[data-show]")).ToHaveCountAsync(0);
            Assert.Contains("rgb(1, 2, 3)", drawn, StringComparison.Ordinal);
        });

        await session.StepAsync("a slow handler shows the bar in Rask's purple when the app has no accent", async () =>
        {
            await LoadAsync(session);

            var drawn = await SlowPressAsync(page, "backgroundImage");

            await Expect(page.Locator(".rask-pending[data-show]")).ToHaveCountAsync(0);
            Assert.Contains("rgb(124, 58, 237)", drawn, StringComparison.Ordinal);
        });

        await session.StepAsync("a reader who asked for less motion sees a still bar", async () =>
        {
            await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            await LoadAsync(session);

            var animation = await SlowPressAsync(page, "animationName");

            Assert.Equal("none", animation);
        });

        await session.StepAsync("at a phone's width a link focuses the new page's main content and announces its title", async () =>
        {
            await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });
            await page.SetViewportSizeAsync(390, 844);
            await LoadAsync(session);

            await LinkFocusesAndAnnouncesAsync(session);
        });
    }

    private static async Task LinkFocusesAndAnnouncesAsync(HookSession session)
    {
        var page = session.Page;

        await page.ClickAsync("#to-two");
        await Expect(page.Locator("#heading")).ToHaveTextAsync("Two");
        await SaysAsync(page, "Two | Heard");

        Assert.Equal("main", await session.FocusAsync());
        await Expect(page.Locator(".rask-route-announcer")).ToHaveAttributeAsync("aria-live", "polite");
        await Expect(page.Locator(".rask-route-announcer")).ToHaveAttributeAsync("aria-atomic", "true");
    }

    // Presses the slow button on a freshly loaded page, reads the bar's computed style while it shows, and waits for
    // the answer.
    private static async Task<string> SlowPressAsync(IPage page, string property)
    {
        await page.ClickAsync("#slow-press");
        await Expect(page.Locator(".rask-pending[data-show]")).ToBeVisibleAsync();
        var drawn = await page.EvaluateAsync<string>(
            "p => getComputedStyle(document.querySelector('.rask-pending__bar'))[p]", property);
        await Expect(page.Locator("#pressed")).ToHaveTextAsync("pressed=1", new() { Timeout = 10_000 });
        return drawn;
    }

    // The first page afresh, with the runtime's announcer in it.
    private static async Task LoadAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/heard/one");
        await AnnouncerAsync(session.Page);
    }

    private static Task AnnouncerAsync(IPage page) =>
        page.WaitForFunctionAsync("() => document.querySelector('.rask-route-announcer') !== null");

    private static Task SaysAsync(IPage page, string title) =>
        page.WaitForFunctionAsync($"t => ({Announced})() === t", title);
}

/// <summary>A small site: a layout with a <c>&lt;main&gt;</c>, two pages, and one with neither main nor heading.</summary>
public sealed partial class NavigationAnnouncedApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Heard"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

[Route("/heard")]
public sealed partial class HeardLayout(RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } title ? title + " | Heard" : "Heard"];

    protected override Component? Render() => Div[Header[P["Heard"]], Main.Id("main")[Outlet]];
}

[Route("one")]
[ParentRoute(typeof(HeardLayout))]
public sealed partial class HeardOnePage : Component
{
    private int _pressed;

    protected override string? PageTitle => "One";

    protected override Component? Render() =>
    [
        H1.Id("heading")["One"],
        Nav[
            NavLink.Href(Routes.HeardOnePage()).Id("to-one")["One"],
            NavLink.Href(Routes.HeardTwoPage()).Id("to-two")["Two"],
            NavLink.Href("/heard/two#part").Id("to-part")["Two, its part"],
            NavLink.Href(Routes.HeardBarePage()).Id("to-bare")["Bare"]
        ],
        Button.Id("press")["press"],
        Button.Id("slow-press").OnClick(PressSlowly)["press slowly"],
        P.Id("pressed")[$"pressed={_pressed}"]
    ];

    private async Task PressSlowly()
    {
        await Task.Delay(TimeSpan.FromMilliseconds(900));
        _pressed++;
    }
}

[Route("two")]
[ParentRoute(typeof(HeardLayout))]
public sealed partial class HeardTwoPage : Component
{
    protected override string? PageTitle => "Two";

    protected override Component? Render() =>
    [
        H1.Id("heading")["Two"],
        Div.Style("height:2400px"),
        Section.Id("part")[P["The part a link names."]]
    ];
}

// Outside the layout: no <main>, no <h1>.
[Route("/heard-bare")]
public sealed partial class HeardBarePage : Component
{
    protected override string? PageTitle => "Bare";

    protected override Component? HeadAssets => Title["Bare | Heard"];

    protected override Component? Render() => P.Id("bare")["Nothing to land on."];
}
