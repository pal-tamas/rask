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

    // The scripts are there and .NET is not: what the reader picks is kept by the browser, and the app's first frame draws over it before the form is sent.
    [Fact]
    public async Task What_the_browser_keeps_of_a_select_and_a_radio_is_sent_with_the_form_once_the_app_is_up()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(EarlyFormJourneyTests) + ".Choices");
        var arrives = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = await BakedAsync(journey, host, static route => route.ContinueAsync(), "/early-choice");
        await page.RouteAsync("**/_framework/dotnet.native.*.wasm", async route =>
        {
            await arrives.Task;
            await route.ContinueAsync();
        });

        await journey.StepAsync("picked and sent while .NET is on its way", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/early-choice");
            await EarlyFormJourneys.ChoosesAndSendsAsync(page, opensTheSelect: true);
        });
        await journey.StepAsync("the app takes it once, with what was picked", async () =>
        {
            arrives.SetResult();
            await EarlyFormJourneys.TheChoicesAreTakenAsync(page, 90_000, openedTheSelect: true);
        });
    }

    // The app's script is there and the runtime is not to be had: main.ts says that it could not start.
    [Fact]
    public async Task Where_the_app_cannot_start_the_form_that_waits_says_that_nothing_was_sent()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(EarlyFormJourneyTests) + ".CannotStart");
        var fails = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = await BakedAsync(journey, host, static route => route.ContinueAsync());
        await page.RouteAsync("**/_framework/dotnet.native.*.wasm", async route =>
        {
            await fails.Task;
            await route.AbortAsync();
        });

        await page.GotoAsync(host.BaseUrl + "/early-form");
        await EarlyFormJourneys.SignInTwiceAsync(page);
        await Expect(page.Locator("#send")).ToHaveAttributeAsync("data-loading", "");
        fails.SetResult();

        await Expect(page.Locator("[data-rask-boot-error]")).ToBeVisibleAsync();
        await EarlyFormJourneys.EveryPressIsAnsweredAsync(page);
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
            await EarlyFormJourneys.EveryPressIsAnsweredAsync(page);
        });
        await journey.StepAsync("what the browser opens by itself it opens, in a panel with a handler too", async () =>
        {
            await Expect(page.Locator("#extra")).ToBeHiddenAsync();
            await page.ClickAsync("#more");
            await Expect(page.Locator("#extra")).ToBeVisibleAsync();
        });
    }

    // The page as a publish bakes it: the markup of its own first drawing, in the shell's body, and the script of the page's head.
    private async Task<IPage> BakedAsync(Journey journey, SignInHost host, Func<IRoute, Task> main, string path = "/early-form")
    {
        var page = journey.Page;
        await page.GotoAsync(host.BaseUrl + path);
        await Expect(page.Locator("#send")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        var drawn = await page.EvaluateAsync<string>(
            "() => [...document.body.children].filter(e => !e.matches('script, [data-rask-managed]')).map(e => e.outerHTML).join('')");
        await page.GotoAsync("about:blank");

        page.Request += (_, request) => _asked.Enqueue(request.Url);
        await page.RouteAsync(host.BaseUrl + path, async route =>
        {
            var shell = await route.FetchAsync();
            var html = (await shell.TextAsync()).Replace("<html", "<html data-rask-prerendered", StringComparison.Ordinal);
            await route.FulfillAsync(new()
            {
                Response = shell,
                Body = EarlySubmit.AddTo(html.Replace("<body data-rask-root>", "<body data-rask-root>" + drawn, StringComparison.Ordinal)),
            });
        });
        await page.RouteAsync("**/main*.js", main);
        return page;
    }
}
