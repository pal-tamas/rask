using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The docs as they are published: every address of the sitemap answers, no link of a page is dead, the search finds a page and the phone's menu opens.</summary>
public sealed partial class PublishedDocsTests(WasmExampleAppFixture app, PlaywrightFixture pw)
{
    [Fact]
    public async Task Every_address_of_the_sitemap_answers_and_no_link_of_any_page_leads_nowhere()
    {
        using var http = new HttpClient { BaseAddress = new Uri(app.BaseUrl) };
        var sitemap = await http.GetStringAsync("/sitemap.xml", TestContext.Current.CancellationToken);
        var pages = Loc().Matches(sitemap).Select(static m => new Uri(m.Groups[1].Value).AbsolutePath).Distinct(StringComparer.Ordinal).ToList();
        Assert.True(pages.Count > 150, $"The sitemap names {pages.Count} addresses.");

        var dead = new ConcurrentBag<string>();
        var links = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        await Parallel.ForEachAsync(pages, new ParallelOptions { MaxDegreeOfParallelism = 12, CancellationToken = TestContext.Current.CancellationToken }, async (path, token) =>
        {
            using var response = await http.GetAsync(path, token);
            if (!response.IsSuccessStatusCode)
            {
                dead.Add($"{path} answers {(int)response.StatusCode}");
                return;
            }

            foreach (Match link in Href().Matches(await response.Content.ReadAsStringAsync(token)))
            {
                links.TryAdd(System.Net.WebUtility.HtmlDecode(link.Groups[1].Value), path);
            }
        });

        await Parallel.ForEachAsync(links, new ParallelOptions { MaxDegreeOfParallelism = 12, CancellationToken = TestContext.Current.CancellationToken }, async (link, token) =>
        {
            using var response = await http.GetAsync(link.Key, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
            {
                dead.Add($"{link.Value} links to {link.Key}, which answers {(int)response.StatusCode}");
            }
        });

        Assert.True(dead.IsEmpty, string.Join("\n", dead.Order(StringComparer.Ordinal).Take(30)));
    }

    [Fact]
    public async Task The_search_finds_a_page_from_the_publish_with_the_keyboard_alone()
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl });
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync("/docs/forms/");
            await page.Keyboard.PressAsync("Control+k");
            await page.Keyboard.TypeAsync("dialog");
            await Expect(page.Locator("#site-search [data-results] a").First).ToContainTextAsync("Dialog");
            await page.Keyboard.PressAsync("Enter");
            await Expect(page).ToHaveURLAsync(new Regex("/docs/components/(alert-)?dialog/?$"));
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_menu_opens_on_a_phone_and_closes_again()
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ViewportSize = new ViewportSize { Width = 390, Height = 844 } });
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync("/docs/forms/");
            var menu = page.Locator("#site-menu");
            await Expect(menu).ToBeHiddenAsync();
            await page.Locator("[data-menu-toggle]").PressAsync("Enter");
            await Expect(menu).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(menu).ToBeHiddenAsync();
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [GeneratedRegex("<loc>([^<]+)</loc>")]
    private static partial Regex Loc();

    // What a page leads to inside the site: a path, without its section and without a site's own files that are not pages to look at.
    [GeneratedRegex("""(?:href|src)="(/[^"#?]*)""")]
    private static partial Regex Href();
}
