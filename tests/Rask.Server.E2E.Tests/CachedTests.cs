using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // small test pages; their <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>Cached.Name(…)[Report]</c> on a live Server page (#1323): the first request waits for the report's data and
///     stores what it drew; every later request — another visitor, another tab — is handed that markup with the report
///     never mounted; and in the live page the stored markup is an island the diff leaves alone while the page around it
///     re-renders. One journey: the island through a desktop's and a phone's presses, then a second visitor.
/// </summary>
/// <remarks>
///     That the first response waits for the report's data and a later one is served the stored markup without a
///     mount is the render alone: Rask.Core.Tests' <c>CachedTests</c> pins it without a browser.
/// </remarks>
public sealed class CachedTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_stored_report_is_an_untouched_island_in_every_live_page_that_is_handed_it()
    {
        await using var session = await HookSession.OpenAsync<CachedPage>(
            playwright, new BrowserNewContextOptions { ViewportSize = new() { Width = 1280, Height = 800 } }, journey: nameof(CachedTests));
        var page = session.Page;
        await Expect(page.Locator("#report caption")).ToContainTextAsync("draw");
        await page.Locator("#report").EvaluateAsync("t => t.__kept = true");
        var caption = await page.Locator("#report caption").TextContentAsync();

        await session.StepAsync("the stored report stays one untouched island while the live page around it renders", async () =>
        {
            await BumpAsync(page, first: 1, last: 3);

            await IslandKeptAsync(page, caption!);
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("at a phone's width the island is still untouched", async () =>
        {
            await page.SetViewportSizeAsync(390, 844);

            await BumpAsync(page, first: 4, last: 6);

            await IslandKeptAsync(page, caption!);
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("a second visitor is handed the first visitor's draw and the report never mounts for them", async () =>
        {
            var mounts = CachedReportProbe.Mounts;
            await using var other = await playwright.Browser.NewContextAsync();
            var second = await other.NewPageAsync();

            await second.GotoAsync(session.BaseUrl + "/");
            await Expect(second.Locator("#report caption")).ToHaveTextAsync(caption!);
            await second.ClickAsync("#bump");
            await Expect(second.Locator("#count")).ToHaveTextAsync("clicked 1");

            Assert.Equal(mounts, CachedReportProbe.Mounts);
        });
    }

    private static async Task BumpAsync(IPage page, int first, int last)
    {
        for (var click = first; click <= last; click++)
        {
            await page.ClickAsync("#bump");
            await Expect(page.Locator("#count")).ToHaveTextAsync($"clicked {click}");
        }
    }

    private static async Task IslandKeptAsync(IPage page, string caption)
    {
        Assert.True(await page.Locator("#report").EvaluateAsync<bool>("t => t.__kept === true"), "the island was replaced");
        await Expect(page.Locator("#report caption")).ToHaveTextAsync(caption);
        await Expect(page.Locator("#report tbody tr")).ToHaveCountAsync(3);
        Assert.True(await page.Locator("#report").IsVisibleAsync());
    }
}

/// <summary>A live counter beside a cached report.</summary>
public sealed partial class CachedPage : Component
{
    private int _clicks;

    protected override Component? HeadAssets => Markup.Title["cached"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Button.Id("bump").OnClick(() => _clicks++)["bump"],
        P.Id("count")[$"clicked {_clicks}"],
        Cached.Name("e2e-report").AcrossUsers().For(TimeSpan.FromMinutes(10))[CachedReportProbe]
    ];
}

/// <summary>Reads its data in OnMount, as a dashboard does, and says which draw it is.</summary>
public sealed partial class CachedReportProbe : Component
{
    private static int _all;
    private int _draw;
    private bool _loaded;

    /// <summary>Every mount of every instance.</summary>
    internal static int Mounts => Volatile.Read(ref _all);

    protected override async Task OnMount()
    {
        _draw = Interlocked.Increment(ref _all);
        await Task.Delay(150);
        _loaded = true;
    }

    protected override Component? Render() =>
        _loaded
            ? Table.Id("report")[
                Caption[$"draw {_draw}"],
                Tbody[Tr[Td["North"], Td["12 400"]], Tr[Td["South"], Td["9 870"]], Tr[Td["East"], Td["15 210"]]]
            ]
            : P["loading"];
}
