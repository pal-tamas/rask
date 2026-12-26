using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A URL per language on the Server host (#1278), in a real browser at a desktop and a phone width: a link keeping
///     the page's language, a switcher moving between them, and a navigation the page makes keeping its prefix — all
///     live, none of it a page load. One journey per width.
/// </summary>
/// <remarks>
///     That the default language is served at the root and German under <c>/de</c>, each with its <c>lang</c>, is the
///     first response alone: Rask.Server.Tests' <c>UrlLanguagesOnTheServerTests</c> pins it without a browser.
/// </remarks>
public sealed class UrlLanguagesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(1280)]
    [InlineData(390)]
    public async Task A_page_moves_between_its_languages_and_keeps_its_own_without_a_page_load(int width)
    {
        await using var session = await HookSession.OpenAsync<UrlLanguagesApp>(
            playwright,
            new BrowserNewContextOptions { ViewportSize = new() { Width = width, Height = 800 }, HasTouch = width < 640 },
            path: "/de/ule/about",
            cultures: c =>
            {
                c.SupportedCultures.Add(Culture.En);
                c.SupportedCultures.Add(Culture.De);
                c.UrlPrefix = true;
            },
            journey: $"{nameof(UrlLanguagesTests)}-{width}");
        var page = session.Page;

        await session.StepAsync("a link clicked on a German page stays under its tag", async () =>
        {
            await Expect(page.Locator("#title")).ToHaveTextAsync("about in de");
            await MarkTheDocumentAsync(page);

            await page.ClickAsync("#to-contact");

            await Expect(page.Locator("#title")).ToHaveTextAsync("contact in de");
            Assert.Equal(session.BaseUrl + "/de/ule/contact", page.Url);
            Assert.True(await TheSameDocumentAsync(page));
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("a navigation the page makes keeps its prefix", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/de/ule/about");
            await Expect(page.Locator("#title")).ToHaveTextAsync("about in de");
            await MarkTheDocumentAsync(page);

            await page.ClickAsync("#go-contact");

            await Expect(page.Locator("#title")).ToHaveTextAsync("contact in de");
            Assert.Equal(session.BaseUrl + "/de/ule/contact", page.Url);
            Assert.True(await TheSameDocumentAsync(page));
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("the switcher moves the page between its languages", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/ule/about?tab=2");
            await Expect(page.Locator("#title")).ToHaveTextAsync("about in en");
            await MarkTheDocumentAsync(page);

            await page.ClickAsync("#in-de");
            await Expect(page.Locator("#title")).ToHaveTextAsync("about in de");
            var german = page.Url;
            var germanLang = await page.GetAttributeAsync("html", "lang");
            await page.ClickAsync("#in-en");
            await Expect(page.Locator("#title")).ToHaveTextAsync("about in en");

            Assert.Equal(session.BaseUrl + "/de/ule/about?tab=2", german);
            Assert.Equal("de", germanLang);
            Assert.Equal(session.BaseUrl + "/ule/about?tab=2", page.Url);
            Assert.Equal("en", await page.GetAttributeAsync("html", "lang"));
            Assert.True(await TheSameDocumentAsync(page));
            Assert.Empty(session.PageErrors);
        });
    }

    // A value only this document holds: still there after a click, the click was a live navigation, not a page load.
    private static Task MarkTheDocumentAsync(IPage page) => page.EvaluateAsync("() => { window.__sameDocument = true; }");

    private static Task<bool> TheSameDocumentAsync(IPage page) => page.EvaluateAsync<bool>("() => window.__sameDocument === true");
}

public sealed partial class UrlLanguagesApp : Component
{
    protected override Component? Render() => Router;
}

[Route("/ule/about")]
public sealed partial class UrlLanguagesAboutPage(RouteState route) : Component
{
    protected override Component? Render() =>
        Main[
            H1.Id("title")[$"about in {UICulture.Name}"],
            Nav[
                NavLink.Href(route.In("en")).Id("in-en")["English"],
                NavLink.Href(route.In("de")).Id("in-de")["Deutsch"]
            ],
            NavLink.Href(Routes.UrlLanguagesContactPage()).Id("to-contact")["Contact"],
            Button.Id("go-contact").OnClick(static () => Routes.UrlLanguagesContactPage().Go())["Go to contact"]
        ];
}

[Route("/ule/contact")]
public sealed partial class UrlLanguagesContactPage : Component
{
    protected override Component? Render() => H1.Id("title")[$"contact in {UICulture.Name}"];
}
