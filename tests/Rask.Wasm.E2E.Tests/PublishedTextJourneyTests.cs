using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A text the publish wrote into the page and the app knows nothing of (<c>data-rask-opaque</c>): the app's start leaves it, and what the reader did in it. A
///     text that comes later is drawn, and the one before it goes.
/// </summary>
public sealed class PublishedTextJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string First = "<p id=words>Steep it for three minutes.</p><details><summary>Why</summary><p>It turns bitter.</p></details>";
    private const string Second = "<p style='height: 1500px'>A long way down.</p>";

    [Fact]
    public async Task A_published_text_stays_as_the_app_starts_and_the_next_pages_text_takes_its_place()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(PublishedTextJourneyTests), new() { ViewportSize = new() { Width = 1000, Height = 500 } });
        var page = journey.Page;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await PublishedAsync(page, host, start.Task);

        await journey.StepAsync("read before the app is there: a fold opened, words marked, the page scrolled", async () =>
        {
            // The held script holds DOMContentLoaded too.
            await page.GotoAsync(host.BaseUrl + "/article/tea", new() { WaitUntil = WaitUntilState.Commit });
            await page.GetByText("Why", new() { Exact = true }).ClickAsync();
            await page.EvaluateAsync("() => { getSelection().selectAllChildren(document.querySelector('#words')); scrollTo({ top: 300, behavior: 'instant' }); }");
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);
        });

        await journey.StepAsync("the app starts: the text and all of that are as they were, and what stands between is live", async () =>
        {
            var before = await page.Locator(".text").First.EvaluateHandleAsync("e => e.firstElementChild");
            start.SetResult();
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0, new() { Timeout = 90_000 });
            await Expect(page.Locator("html[data-rask-busy]")).ToHaveCountAsync(0);

            Assert.True(await before.EvaluateAsync<bool>("e => e === document.querySelector('#words')"), "the text was drawn anew");
            Assert.True(await page.Locator("details").EvaluateAsync<bool>("e => e.open"), "the fold closed");
            Assert.Equal("Steep it for three minutes.", (await page.EvaluateAsync<string>("() => getSelection().toString()")).Trim());
            Assert.Equal(300, await page.EvaluateAsync<int>("() => Math.round(scrollY)"));
            await page.ClickAsync("#cups");
            await Expect(page.Locator("#cups")).ToHaveTextAsync("1 cups");
            await Expect(page.Locator("#words")).ToHaveTextAsync("Steep it for three minutes.");
        });

        await journey.StepAsync("a move to another page draws that one's text, and Back this one's again", async () =>
        {
            await page.ClickAsync("#to-coffee");
            await Expect(page.Locator(".text")).ToHaveTextAsync(["About coffee, fetched.", "More about coffee, fetched."]);
            await Expect(page.Locator("#words")).ToHaveCountAsync(0);

            await page.GoBackAsync();
            await Expect(page.Locator(".text")).ToHaveTextAsync(["About tea, fetched.", "More about tea, fetched."]);
            await page.ClickAsync("#cups");
            await Expect(page.Locator("#cups")).ToHaveTextAsync("1 cups");
        });
    }

    [Fact]
    public async Task A_page_the_app_starts_on_from_its_empty_shell_fetches_its_text()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(PublishedTextJourneyTests) + "-shell");

        await journey.Page.GotoAsync(host.BaseUrl + "/article/tea");

        await Expect(journey.Page.Locator(".text")).ToHaveTextAsync(["About tea, fetched.", "More about tea, fetched."], new() { Timeout = 90_000 });
    }

    // The page as a publish writes it: the app's own first drawing, with the texts in their places, in the document the shell makes.
    private static async Task PublishedAsync(IPage page, SignInHost host, Task start)
    {
        var address = host.BaseUrl + "/article/tea";
        await page.GotoAsync(address);
        await Expect(page.Locator(".text")).ToHaveCountAsync(2, new() { Timeout = 90_000 });
        var drawn = await page.EvaluateAsync<string>(
            """
            texts => {
                document.querySelectorAll('.text').forEach((e, i) => { e.innerHTML = texts[i]; });
                return [...document.body.children].filter(e => !e.matches('script, [data-rask-managed]')).map(e => e.outerHTML).join('');
            }
            """, new[] { First, Second });
        await page.GotoAsync("about:blank");

        await page.RouteAsync(address, async route =>
        {
            var shell = await route.FetchAsync();
            var html = (await shell.TextAsync()).Replace("<html", "<html data-rask-prerendered", StringComparison.Ordinal);
            await route.FulfillAsync(new() { Response = shell, Body = html.Replace("<body data-rask-root>", "<body data-rask-root>" + drawn, StringComparison.Ordinal) });
        });
        await page.RouteAsync("**/main*.js", async route =>
        {
            await start;
            await route.ContinueAsync();
        });
    }
}
