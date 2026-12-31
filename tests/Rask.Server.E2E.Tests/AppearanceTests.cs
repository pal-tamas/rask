using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // small test pages; their <head> is the script alone

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Dark mode on a server's page with no kit: dark before its body is read, kept over a navigation, a reload and in the reader's other tabs, and the
///     machine's own choice until there is one. On a prerendered WebAssembly site it is the site's <c>DarkModeTests</c>.
/// </summary>
public sealed class AppearanceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reader_turns_a_page_dark_and_it_stays_so(bool overHttp)
    {
        await using var session = await HookSession.OpenAsync<AppearanceApp>(
            playwright, new() { ColorScheme = ColorScheme.Light }, path: "/look", blockWebSockets: overHttp, journey: nameof(AppearanceTests) + (overHttp ? "-http" : ""));
        var page = session.Page;

        await session.StepAsync("a light machine starts light, and the page follows it when it turns", async () =>
        {
            Assert.False(await StartedDarkAsync(page));
            await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
            await Expect(page.Locator("html")).ToHaveClassAsync("dark");
            await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
            await Expect(page.Locator("html")).Not.ToHaveClassAsync("dark");
        });

        await session.StepAsync("the button turns it, and the page the link opens stays dark", async () =>
        {
            await page.Locator("#turn").ClickAsync();
            await Expect(page.Locator("html")).ToHaveClassAsync("dark");
            await page.Locator("#on").ClickAsync();

            await Expect(page.Locator("h1")).ToHaveTextAsync("Second");
            await Expect(page.Locator("html")).ToHaveClassAsync("dark");
        });

        await session.StepAsync("a reload on the light machine is dark before the body is read", async () =>
        {
            await page.ReloadAsync();

            Assert.True(await StartedDarkAsync(page));
        });

        await session.StepAsync("a second tab starts dark, and turning it light turns the first", async () =>
        {
            var second = await page.Context.NewPageAsync();
            await second.GotoAsync(page.Url);
            Assert.True(await StartedDarkAsync(second));
            await second.EvaluateAsync("() => { Rask.appearance = 'light'; }");

            await Expect(page.Locator("html")).Not.ToHaveClassAsync("dark");
            Assert.Equal("light", await page.EvaluateAsync<string>("() => Rask.appearance"));
        });
    }

    // What the first thing in the body saw of <html>: nothing is painted before the body.
    private static Task<bool> StartedDarkAsync(IPage page) => page.EvaluateAsync<bool>("() => window.startedDark");
}

public sealed partial class AppearanceApp : Component
{
    protected override Component? HeadAssets => [Markup.Title["appearance"], AppearanceScript];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Script[Raw.Value("window.startedDark = document.documentElement.classList.contains('dark');")],
        Router,
    ];
}

[Route("/look")]
public sealed partial class LookPage : Component
{
    protected override Component? Render() =>
    [
        H1["First"],
        Button.Id("turn").Attributes(("onclick", "Rask.dark = !Rask.dark"))["Dark"],
        NavLink.Id("on").Href(Routes.LookSecondPage())["On"],
    ];
}

[Route("/look/second")]
public sealed partial class LookSecondPage : Component
{
    protected override Component? Render() => H1["Second"];
}
