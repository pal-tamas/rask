using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A page's title in its layout's breadcrumb and in the tab, in a real browser (#1239): the last crumb is
///     never missing — not across a navigation, not after a rename. One journey: from the list to a record and a
///     rename, then a record opened by its address whose presses after the title settled are all small diffs.
/// </summary>
/// <remarks>
///     <see cref="WatchCrumbsAsync" /> records the crumb and the tab title after every change to the document,
///     so a frame that showed the layout without its page's name would be in the list. The document as served, with
///     the crumb and the tab title in it before any script runs, is Rask.Server.Tests' <c>PageTitleTests</c>.
/// </remarks>
public sealed class PageTitleTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Seen = "() => window.__seen.filter((s, i, all) => i === 0 || all[i - 1] !== s)";

    [Fact]
    public async Task The_last_crumb_and_the_tab_title_follow_the_page_and_a_press_after_them_is_a_small_diff()
    {
        await using var session = await HookSession.OpenAsync<CrumbApp>(
            playwright, new() { ViewportSize = new() { Width = 1280, Height = 800 } }, beforeLoad: WatchCrumbsAsync, path: "/crumbs",
            journey: nameof(PageTitleTests));
        var page = session.Page;

        await session.StepAsync("going from the list to a record and renaming it never shows the layout without a crumb", async () =>
        {
            await Expect(page.Locator("#crumb")).ToHaveTextAsync("Viszonylatok");
            await page.EvaluateAsync("() => { window.__stayed = true; }");

            await page.ClickAsync("#edit-3");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Third módosítása");
            await page.ClickAsync("#rename");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Renamed módosítása");

            await Expect(page).ToHaveTitleAsync("Renamed módosítása | ESZAF");
            Assert.True(await page.EvaluateAsync<bool>("() => window.__stayed === true"), "the navigation reloaded the document");
            Assert.Equal(
                [
                    "Third módosítása ~ Third módosítása | ESZAF",
                    "Renamed módosítása ~ Renamed módosítása | ESZAF",
                ],
                await page.EvaluateAsync<string[]>(Seen));
            Assert.Empty(session.PageErrors);
        });

        // The layout's own state is what the first press after the title settles changes (#1303).
        var frames = SocketFrames.Of(page);

        await session.StepAsync("every press after the title settled is answered with a small diff, the first one too", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/crumbs/3");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Third módosítása");
            await frames.OpenedAsync();
            frames.Clear();

            await PressAsync(page, first: 1, last: 3);

            Assert.Empty(frames.FullPages);
            Assert.True(frames.LargestReply < 600, $"a press sent {frames.LargestReply} bytes:\n{frames.Trace()}");
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("at a phone's width the presses are still small diffs", async () =>
        {
            await page.SetViewportSizeAsync(390, 844);
            frames.Clear();

            await PressAsync(page, first: 4, last: 6);

            Assert.Empty(frames.FullPages);
            Assert.True(frames.LargestReply < 600, $"a press sent {frames.LargestReply} bytes:\n{frames.Trace()}");
            Assert.Empty(session.PageErrors);
        });
    }

    private static async Task PressAsync(IPage page, int first, int last)
    {
        for (var press = first; press <= last; press++)
        {
            await page.ClickAsync("#count");
            await Expect(page.Locator("#count")).ToHaveTextAsync($"pressed {press}");
        }
    }

    // The crumb and the tab title, noted after every mutation of the page once the served document has been
    // parsed — while it is still arriving the layout is there before its crumb, which is the parser and no frame.
    // What the runtime keeps beside the page (data-rask-managed) is no frame either: on a loaded runner the press
    // waits past the progress bar's delay, and the bar going in is a mutation made while the list is still drawn.
    private static Task WatchCrumbsAsync(IPage page) =>
        page.AddInitScriptAsync(
            """
            window.__seen = [];
            const managed = node => {
                const element = node.nodeType === Node.ELEMENT_NODE ? node : node.parentElement;
                return !!element && !!element.closest('[data-rask-managed]');
            };
            const ofThePage = record => {
                const nodes = [...record.addedNodes, ...record.removedNodes];
                return !managed(record.target) && (nodes.length === 0 || !nodes.every(managed));
            };
            new MutationObserver(records => {
                if (document.readyState === 'loading' || !document.getElementById('crumbs')) return;
                if (!records.some(ofThePage)) return;
                const crumb = document.getElementById('crumb');
                window.__seen.push((crumb ? crumb.textContent : '(none)') + ' ~ ' + document.title);
            }).observe(document, { subtree: true, childList: true, characterData: true });
            """);
}

/// <summary>An app whose layout shows the page's title as the last breadcrumb and in the tab.</summary>
public sealed partial class CrumbApp : Component
{
    protected override Component? Render() => Router;
}

[Route("/crumbs")]
public sealed partial class CrumbLayout(RouteState route) : Component
{
    // The layout's own state, as a menu's or a modal's is: what the first press after the title settles changes (#1303).
    private int _presses;

    protected override Component? HeadAssets => Title[route.Title is { } t ? $"{t} | ESZAF" : "ESZAF"];

    protected override Component? Render() =>
    [
        Nav.Id("crumbs")[
            NavLink.Href(Routes.CrumbListPage()).Id("home")["Home"],
            route.Title is { } t ? Span.Id("crumb")[t] : null
        ],
        Button.Id("count").OnClick(() => _presses++)["pressed " + _presses],
        Main[Outlet],
    ];
}

[Route("")]
[ParentRoute(typeof(CrumbLayout))]
public sealed partial class CrumbListPage : Component
{
    protected override string? PageTitle => "Viszonylatok";

    protected override Component? Render() => NavLink.Href(Routes.CrumbEditPage(3)).Id("edit-3")["Third"];
}

[Route("{Id}")]
[ParentRoute(typeof(CrumbLayout))]
public sealed partial class CrumbEditPage : Component
{
    private string? _name;

    [RouteParam] public int Id { get; set; }

    protected override string? PageTitle => _name is { } name ? $"{name} módosítása" : null;

    protected override async Task OnUpdated() => _name = await Find(Id);

    protected override Component? Render() =>
    [
        H1.Id("heading")[PageTitle ?? "Nincs ilyen viszonylat"],
        Button.Id("rename").OnClick(() => _name = "Renamed")["rename"],
    ];

    // A store that answers at once, as an in-process query that finds its row cached does.
    private static Task<string?> Find(int id) => Task.FromResult<string?>(id == 3 ? "Third" : null);
}
