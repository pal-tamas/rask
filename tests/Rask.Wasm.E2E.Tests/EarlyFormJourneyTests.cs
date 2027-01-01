using System.Collections.Concurrent;
using Microsoft.Playwright;
using Rask.Core.Live;
using Rask.Server.E2E.Tests;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A page baked into its document shows a form long before .NET is there to take it: pressed then, it is kept and sent once the app is up, and never
///     written into the address. On the server: <c>EarlyFormTests</c>, over the same page.
/// </summary>
public sealed class EarlyFormJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The page as a publish bakes it: the markup of its first drawing, in the shell's body, and the script of the page's head.
    private const string Baked =
        "<main><div><form id=\"sign-in\" method=\"post\" data-rask-on-submit=\"baked\"><input id=\"name\" name=\"Name\" value=\"\">"
        + "<input id=\"password\" name=\"Password\" type=\"password\" value=\"\"><button id=\"send\" type=\"submit\">Sign in</button></form>"
        + "<p id=\"said\">0 as nobody</p></div></main>";

    private readonly ConcurrentQueue<string> _asked = new();

    [Fact]
    public async Task A_form_pressed_on_the_baked_page_is_sent_once_when_the_app_is_up()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(EarlyFormJourneyTests));
        var page = await BakedAsync(journey, host, async route =>
        {
            await Task.Delay(3000);
            await route.ContinueAsync();
        });

        await journey.StepAsync("pressed twice while the app is on its way", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/early-form", new() { WaitUntil = WaitUntilState.Commit });
            await EarlyFormJourneys.SignInTwiceAsync(page);
            EarlyFormJourneys.NothingTypedIsInAnAddress(page, _asked);
        });
        await journey.StepAsync("the app takes it once, with all that was typed", async () =>
        {
            await EarlyFormJourneys.ItIsTakenOnceAsync(page, 90_000);
            EarlyFormJourneys.NothingTypedIsInAnAddress(page, _asked);
        });
        await journey.StepAsync("from here on it is a form like any other", async () =>
        {
            await page.ClickAsync("#send");
            await Expect(page.Locator("#said")).ToHaveTextAsync("2 as Ada with 13 characters");
        });
    }

    [Fact]
    public async Task Where_the_app_never_comes_up_the_form_stays_on_the_page()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(Where_the_app_never_comes_up_the_form_stays_on_the_page));
        var page = await BakedAsync(journey, host, static route => route.AbortAsync());

        await journey.StepAsync("pressed, and nothing leaves", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/early-form", new() { WaitUntil = WaitUntilState.Commit });
            await EarlyFormJourneys.SignInTwiceAsync(page);

            Assert.Equal("Ada", await page.InputValueAsync("#name"));
            EarlyFormJourneys.NothingTypedIsInAnAddress(page, _asked);
        });
    }

    private async Task<IPage> BakedAsync(Journey journey, SignInHost host, Func<IRoute, Task> main)
    {
        var page = journey.Page;
        page.Request += (_, request) => _asked.Enqueue(request.Url);
        await page.RouteAsync(host.BaseUrl + "/early-form", async route =>
        {
            var shell = await route.FetchAsync();
            var html = await shell.TextAsync();
            await route.FulfillAsync(new()
            {
                Response = shell,
                Body = EarlySubmit.AddTo(html.Replace("<body data-rask-root>", "<body data-rask-root>" + Baked, StringComparison.Ordinal)),
            });
        });
        await page.RouteAsync("**/main*.js", main);
        return page;
    }
}
