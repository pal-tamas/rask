using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A plain link to a <c>#fragment</c> of the page is the browser's own move: the address keeps the fragment, the
///     anchor scrolls into view, Back and Forward walk between fragments, and nothing is asked of the server (#1310).
///     One journey at a desktop and one at a phone width: a link to a fragment, Back and Forward between two, and Back
///     from another page to the fragment it left.
/// </summary>
/// <remarks>
///     The runtime half both hosts share is <c>rask-fragment.ts</c>; the WebAssembly host's journey is the site's
///     <c>FragmentNavigationWasmTests</c>.
/// </remarks>
public sealed class FragmentNavigationTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Navigates = "() => window.__kept.filter(frame => frame.includes('\"navigate\"')).length";

    private static readonly Regex AtFar = new("/long#far$", RegexOptions.None, TimeSpan.FromSeconds(1));

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(390, 844)]
    public async Task Fragments_are_walked_by_the_browser_alone_and_Back_from_another_page_returns_to_one(int width, int height)
    {
        await using var session = await HookSession.OpenAsync<FragmentPage>(
            playwright, new() { ViewportSize = new() { Width = width, Height = height } }, SentFrames.Keep, path: "/long",
            journey: $"{nameof(FragmentNavigationTests)}-{width}");
        var page = session.Page;
        await ReadyAsync(page);

        await session.StepAsync("a link to a fragment keeps it in the address and scrolls to its anchor", async () =>
        {
            await page.ClickAsync("#to-far");
            await SettledAsync(page);

            await Expect(page).ToHaveURLAsync(AtFar);
            await Expect(page.Locator("#far")).ToBeInViewportAsync();
            Assert.Equal(0, await page.EvaluateAsync<int>(Navigates));
        });

        await session.StepAsync("Back and Forward walk between fragments without asking the server", async () =>
        {
            await LoadAsync(session);
            await page.ClickAsync("#to-far");
            await page.ClickAsync("#to-farther");
            await Expect(page.Locator("#farther")).ToBeInViewportAsync();

            await page.GoBackAsync();
            await SettledAsync(page);
            await Expect(page).ToHaveURLAsync(AtFar);
            await Expect(page.Locator("#far")).ToBeInViewportAsync();
            await page.GoBackAsync();
            await SettledAsync(page);
            await Expect(page).ToHaveURLAsync(new Regex("/long$", RegexOptions.None, TimeSpan.FromSeconds(1)));
            await page.GoForwardAsync();
            await SettledAsync(page);

            await Expect(page).ToHaveURLAsync(AtFar);
            await Expect(page.Locator("#far")).ToBeInViewportAsync();
            Assert.Equal(0, await page.EvaluateAsync<int>(Navigates));
        });

        await session.StepAsync("Back from another page returns to the fragment it left", async () =>
        {
            await LoadAsync(session);
            await page.ClickAsync("#to-far");
            await page.ClickAsync("#to-other");
            await Expect(page.Locator("#where")).ToHaveTextAsync("path=/other");

            await page.GoBackAsync();
            await Expect(page.Locator("#where")).ToHaveTextAsync("path=/long");

            await Expect(page).ToHaveURLAsync(AtFar);
        });
    }

    // The page afresh, at its top, with its own count of the frames it sent.
    private static async Task LoadAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/long");
        await ReadyAsync(session.Page);
    }

    private static Task ReadyAsync(IPage page) =>
        page.WaitForFunctionAsync("() => document.querySelector('[data-rask-root]') !== null && window.__kept.length > 0");

    // Two frames on: whatever the click's popstate would have sent has left the page by now.
    private static Task SettledAsync(IPage page) =>
        page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
}

/// <summary>A page taller than the screen, with links to two anchors far down it and a link to another path.</summary>
public sealed partial class FragmentPage(RouteState route) : Component
{
    protected override Component? HeadAssets => Markup.Title["fragments"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("where")[$"path={route.Path}"],
        A.Href("#far").Id("to-far")["far"],
        NavLink.Href("/other").Id("to-other")["other"],
        Div.Style("height: 3000px")["top"],
        H2.Id("far")["Far"],
        A.Href("#farther").Id("to-farther")["farther"],
        Div.Style("height: 3000px")["middle"],
        H2.Id("farther")["Farther"],
        Div.Style("height: 3000px")["bottom"]
    ];
}
