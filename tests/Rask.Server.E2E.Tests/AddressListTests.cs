using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A <c>[QueryParam]</c> member is the page's address: a reader types, chooses, submits and goes back, over the socket and,
///     where that is refused, over plain requests. The same walk in WebAssembly is <c>AddressListJourneyTests</c>.
/// </summary>
public sealed class AddressListTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reader_filters_a_list_by_the_members_of_its_address(bool overHttp)
    {
        await using var session = await HookSession.OpenAsync<AddressListApp>(
            playwright, path: "/address-list", blockWebSockets: overHttp, journey: nameof(AddressListTests) + (overHttp ? "-http" : ""));
        var page = session.Page;

        await session.StepAsync("a search is typed with a blank in it", () => AddressListJourneys.SearchesAsync(page));
        await session.StepAsync("a size is chosen and a page is turned", () => AddressListJourneys.ChoosesAsync(page));
        await session.StepAsync("a link, and Back", () => AddressListJourneys.GoesBackAsync(page));
        await session.StepAsync("a form moves all of it at its submit", () => AddressListJourneys.SubmitsAsync(page));
        await session.StepAsync("an answer to an older address arrives last", () => AddressListJourneys.KeepsTheNewerAnswerAsync(page));
        await session.StepAsync("a form that asks before it is left is not asked", () => AddressListJourneys.DoesNotAskAsync(page));
    }

    [Fact]
    public async Task An_address_opens_filtered_before_any_script_and_each_tab_keeps_its_own()
    {
        await using var session = await HookSession.OpenAsync<AddressListApp>(playwright, path: "/address-list?search=pine&size=large&page=2", journey: nameof(AddressListTests) + "-tabs");
        var first = session.Page;

        await session.StepAsync("the page a browser with no script gets holds the rows and the fields", async () =>
        {
            await using var plain = await playwright.Browser.NewContextAsync(new() { JavaScriptEnabled = false });
            var page = await plain.NewPageAsync();
            await page.GotoAsync(first.Url);

            await Expect(page.Locator("#rows")).ToHaveTextAsync("red pine Large 11");
            await Expect(page.Locator("#search")).ToHaveValueAsync("pine");
            await Expect(page.Locator("#size")).ToHaveValueAsync("Large");
        });

        await session.StepAsync("two tabs of one reader each move their own address", async () =>
        {
            var second = await first.Context.NewPageAsync();
            await second.GotoAsync(first.Url);
            await second.Locator("#size").SelectOptionAsync("Small");
            await Expect(second.Locator("#rows")).ToHaveTextAsync("red pine Small 1, red pine Small 3");
            await first.Locator("#search").FillAsync("oak");

            await Expect(first.Locator("#rows")).ToHaveTextAsync("red oak Large 6, red oak Large 8, red oak Large 10");
            await Expect(second.Locator("#rows")).ToHaveTextAsync("red pine Small 1, red pine Small 3");
            Assert.EndsWith("?search=pine&size=small", second.Url, StringComparison.Ordinal);
            Assert.EndsWith("?search=oak&size=large", first.Url, StringComparison.Ordinal);
        });
    }
}

public sealed partial class AddressListApp : Component
{
    protected override Component? HeadAssets => Markup.Title["address list"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}
