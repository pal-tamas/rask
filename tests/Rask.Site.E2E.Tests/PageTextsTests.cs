using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The docs' texts as a reader meets them in the published app: in the page he opens, fetched for the one he moves to, and there again when he goes back.</summary>
public sealed class PageTextsTests(WasmExampleAppFixture app, PlaywrightFixture pw) : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    private ILocator Text(string slug) => Page.Locator($"#text-docs-{slug}");

    private ILocator MenuLink(string slug) => Page.Locator($"#site-menu a[href='/docs/{slug}/']");

    [Fact]
    public Task The_page_he_opens_keeps_its_text_and_asks_for_none() => RunAsync(async () =>
    {
        var asked = await AskedAsync();
        await Page.GotoAsync("/docs/forms/", new PageGotoOptions { WaitUntil = WaitUntilState.Commit });
        await Text("forms").EvaluateAsync("text => window.seen = text");

        await WaitForInteractiveAsync(60_000);

        Assert.True(await Text("forms").EvaluateAsync<bool>("text => text === window.seen && text.innerText.length > 500"));
        Assert.Empty(asked);
    });

    [Fact]
    public Task The_page_he_moves_to_has_its_text_its_sections_and_its_code_to_copy_and_back_he_is_where_he_was() => RunAsync(async () =>
    {
        await Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        var asked = await AskedAsync();
        await Page.GotoAsync("/docs/forms/");
        await WaitForInteractiveAsync(60_000);
        await Page.EvaluateAsync("""
            () => {
                window.moves = [];
                addEventListener('scroll', () => moves.push(Math.round(scrollY)));
                addEventListener('popstate', () => moves.push(location.pathname + location.hash));
                // What of the page changes its height from one frame to the next, and with it the place of all that is below.
                const heights = new Map();
                const look = () => {
                    for (const part of document.querySelectorAll('article *:not(code *)')) {
                        const height = part.getBoundingClientRect().height;
                        if (heights.has(part) && heights.get(part) !== height) moves.push(`${part.tagName} "${part.textContent.slice(0, 20)}" ${heights.get(part)}>${height}`);
                        heights.set(part, height);
                    }
                    requestAnimationFrame(look);
                };
                look();
                scrollTo({ top: 900, behavior: 'instant' });
            }
            """);
        // The page has said so itself before he goes on: what Back returns to is the place the browser knew as he left.
        await EventuallyAsync("() => moves.includes(900) && scrollY === 900", "() => `never at 900: ${scrollY}, ${moves.join(' ')}`");

        await MenuLink("routing").ClickAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Routing");
        await Expect(Text("routing").Locator("h2").First).ToBeVisibleAsync();
        Assert.Single(asked);
        Assert.Equal(0, await Page.EvaluateAsync<double>("() => scrollY"));

        // A section's link and the button over the code answer in a text that came later as in one that was there.
        var section = Page.Locator("#sections-text-docs-routing a").Last;
        var id = (await section.GetAttributeAsync("href"))!.Split('#')[1];
        await section.ClickAsync();
        await Expect(Page.Locator($"[id='{id}']")).ToBeInViewportAsync();
        await Text("routing").Locator("[data-rask-copy]").First.ClickAsync();
        Assert.NotEmpty(await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()"));

        asked.Clear();
        await Page.GoBackAsync();
        await Page.GoBackAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Forms");
        await Expect(Text("forms").Locator("h2").First).ToBeAttachedAsync();
        await EventuallyAsync("() => scrollY === 900", "() => `at ${scrollY} of ${document.documentElement.scrollHeight}: ${moves.join(' ')}`");
        Assert.Empty(asked);
    });

    [Fact]
    public Task A_link_to_a_section_of_another_page_leads_to_it_though_its_text_comes_later() => RunAsync(async () =>
    {
        await Page.GotoAsync("/docs/forms/");
        await WaitForInteractiveAsync(60_000);
        // Held in the page: the service worker asks for it, past any route of the page's.
        await Page.EvaluateAsync("""
            () => {
                const fetched = window.fetch;
                window.fetch = async (...asked) => {
                    if (String(asked[0]?.url ?? asked[0]).endsWith('/article.html')) await new Promise(arrives => window.arrive = arrives);
                    return fetched(...asked);
                };
            }
            """);
        var id = Regex.Matches(await (await Page.APIRequest.GetAsync("/docs/routing/article.html")).TextAsync(), "<h2 id=\"([^\"]+)\"").Last().Groups[1].Value;
        await MenuLink("routing").EvaluateAsync("(link, id) => { link.href += '#' + id; link.click(); }", id);

        await Expect(Page.Locator("h1")).ToHaveTextAsync("Routing");
        await Expect(Page.Locator("[aria-busy=true]")).ToHaveCountAsync(1);
        await Page.EvaluateAsync("() => window.arrive()");

        await Expect(Page.Locator($"[id='{id}']")).ToBeInViewportAsync();
    });

    [Fact]
    public Task A_text_that_does_not_come_says_so_and_can_be_asked_for_again() => RunAsync(async () =>
    {
        await AskedAsync();
        await Page.GotoAsync("/docs/forms/");
        await WaitForInteractiveAsync(60_000);
        await Page.Context.SetOfflineAsync(true);

        await MenuLink("routing").ClickAsync();
        await Expect(Page.Locator("[role=alert]")).ToContainTextAsync("did not come");
        await Page.Context.SetOfflineAsync(false);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Try again" }).ClickAsync();

        await Expect(Text("routing").Locator("h2").First).ToBeVisibleAsync();
        await Expect(Page.Locator("[role=alert]")).ToHaveCountAsync(0);
    });

    [Fact]
    public Task A_guide_he_never_opened_can_be_read_without_a_connection() => RunAsync(async () =>
    {
        await Page.GotoAsync("/docs/forms/");
        await WaitForInteractiveAsync(60_000);
        // The list is written last: every text is kept by then.
        await EventuallyAsync("async () => !!(await caches.match('/docs/articles.json'))", "async () => (await (await caches.open('rask-cache-v1')).keys()).length + ' files kept'");

        await Page.Context.SetOfflineAsync(true);
        await MenuLink("routing").ClickAsync();

        await Expect(Text("routing").Locator("h2").First).ToBeVisibleAsync();
    });

    // Polled from here: WaitForFunction takes the promise of an async question for a yes.
    private async Task EventuallyAsync(string isSo, string otherwise)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!await Page.EvaluateAsync<bool>(isSo))
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail(await Page.EvaluateAsync<string>(otherwise));
            }

            await Task.Delay(250, TestContext.Current.CancellationToken);
        }
    }

    // The texts the page asks for by itself from here on. What is kept for later (texts.js) is another test's.
    private async Task<List<string>> AskedAsync()
    {
        await Page.RouteAsync("**/texts.js", static route => route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/javascript", Body = "" }));
        var asked = new List<string>();
        Page.Request += (_, request) =>
        {
            if (request.Url.EndsWith("/article.html", StringComparison.Ordinal))
            {
                asked.Add(request.Url);
            }
        };
        return asked;
    }
}
