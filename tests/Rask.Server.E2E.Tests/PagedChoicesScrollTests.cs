using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A pillbox over 500 searched products that pages as its list scrolls (<c>.Choices((typed, page) =&gt; …)</c>, #1354),
///     in a real browser over the real socket, at a desktop's width and a phone's: the wheel and the End key reach the last
///     product, a search narrows the list and scrolling loads the rest of what it found, and a product of the third page is
///     picked. An app's product picker showed its first twenty and could not be scrolled past them. One journey on one
///     host: each walk at each width on a load of its own, as each starts from the list's first page.
/// </summary>
public sealed class PagedChoicesScrollTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Opener = "#products-at [data-ui-pillbox-trigger]";

    private const string Box = "#products-at [data-rask-list-window]";

    private const string Search = "#products-at [data-ui-pillbox-search] input";

    [Fact]
    public async Task A_paged_list_scrolls_to_its_last_product_narrows_to_a_search_and_picks_a_product_of_its_third_page()
    {
        await using var session = await HookSession.OpenAsync<PagedChoicesPage>(
            playwright, new BrowserNewContextOptions { ViewportSize = new() { Width = 1280, Height = 844 } }, journey: nameof(PagedChoicesScrollTests));
        var page = session.Page;
        var firstLoad = true;

        // The list open on a load of its own at `width`: every walk starts from its first page, and the session's own
        // load is the first walk's.
        async Task<ILocator> FreshListAsync(int width)
        {
            await page.SetViewportSizeAsync(width, 844);
            if (!firstLoad)
            {
                await page.GotoAsync(session.BaseUrl + "/");
            }

            firstLoad = false;
            return await OpenListAsync(session);
        }

        foreach (var width in new[] { 1280, 390 })
        {
            foreach (var how in new[] { "wheel", "end" })
            {
                await session.StepAsync($"at {width} px, the {how} alone loads page after page to the last product, which is picked", async () =>
                {
                    var box = await FreshListAsync(width);

                    await ToTheRowAsync(page, box, PagedChoicesPage.NameOf(500), how);
                    await box.Locator("[title='" + PagedChoicesPage.NameOf(500) + "']").ClickAsync();

                    await Expect(page.Locator("#picked")).ToHaveTextAsync("500");
                    Assert.Equal("500", await box.Locator("[role=option]").Last.GetAttributeAsync("aria-setsize"));
                });
            }

            await session.StepAsync($"at {width} px, a search narrows the list and scrolling loads the rest of what it found", async () =>
            {
                var box = await FreshListAsync(width);
                await page.Locator(Search).FillAsync("product 4");
                await Expect(box.Locator("[title='" + PagedChoicesPage.NameOf(400) + "']")).ToBeVisibleAsync();

                await ToTheRowAsync(page, box, PagedChoicesPage.NameOf(499), "wheel");

                Assert.EndsWith(" 100", await box.GetAttributeAsync("data-rask-list-window"), StringComparison.Ordinal);
                await Expect(box.Locator("[title='" + PagedChoicesPage.NameOf(399) + "']")).ToHaveCountAsync(0);
                Assert.Equal("100", await box.Locator("[role=option]").Last.GetAttributeAsync("aria-setsize"));
            });

            await session.StepAsync($"at {width} px, a product of the third page is picked", async () =>
            {
                var box = await FreshListAsync(width);

                await ToTheRowAsync(page, box, PagedChoicesPage.NameOf(125), "wheel");
                await box.Locator("[title='" + PagedChoicesPage.NameOf(125) + "']").ClickAsync();

                await Expect(page.Locator("#picked")).ToHaveTextAsync("125");
                await Expect(page.Locator(Opener)).ToContainTextAsync(PagedChoicesPage.NameOf(125));
            });
        }
    }

    private static async Task<ILocator> OpenListAsync(HookSession session)
    {
        var page = session.Page;
        await session.HooksLoadedAsync();
        await page.Locator(Opener).ClickAsync();
        var box = page.Locator(Box);
        await Expect(box).ToBeVisibleAsync();
        await Expect(box.Locator("[title='" + PagedChoicesPage.NameOf(1) + "']")).ToBeVisibleAsync();
        return box;
    }

    // Scrolls the way a reader does until the row is in the box: each step that reaches the end of the rows here loads the
    // next page, and the box goes on from there.
    private static async Task ToTheRowAsync(IPage page, ILocator box, string name, string how)
    {
        var row = box.Locator("[title='" + name + "']");
        if (how == "wheel")
        {
            await box.HoverAsync();
        }

        for (var i = 0; i < 400 && !await InSightAsync(box, row); i++)
        {
            if (how == "wheel")
            {
                // Less than the box is tall, so no row is scrolled past unseen.
                await page.Mouse.WheelAsync(0, 200);
            }
            else
            {
                await page.Keyboard.PressAsync("End");
            }

            await page.WaitForTimeoutAsync(60);
        }

        Assert.True(await InSightAsync(box, row), name + " was never scrolled into the box");
    }

    private static async Task<bool> InSightAsync(ILocator box, ILocator row) =>
        await row.CountAsync() == 1 && await row.EvaluateAsync<bool>(
            """
            (row) => {
                const box = row.closest('[data-rask-list-window]'), at = row.getBoundingClientRect(), b = box.getBoundingClientRect();
                return at.top >= b.top - 1 && at.bottom <= b.bottom + 1;
            }
            """);
}

/// <summary>A pillbox over 500 products, searched and paged by the store, as an app's product picker reads its table.</summary>
public sealed partial class PagedChoicesPage : Component
{
    private const int Products = 500;

    private ICollection<int> _picked = [];

    internal static string NameOf(int id) => "Product " + id.ToString("000", CultureInfo.InvariantCulture);

    // The store: the products whose name holds what was typed, in the order of their ids, a page of them.
    private static Task<IReadOnlyList<Ui.Choice<int>>> Find(string typed, Ui.ChoicePage page) =>
        Task.FromResult<IReadOnlyList<Ui.Choice<int>>>(
            [
                .. Enumerable.Range(1, Products)
                    .Where(id => NameOf(id).Contains(typed, StringComparison.OrdinalIgnoreCase))
                    .Skip(page.Skip).Take(page.Take)
                    .Select(id => new Ui.Choice<int>(id, NameOf(id))),
            ]);

    protected override Component? HeadAssets => [Markup.Title["paged choices"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override Component? Render() => Main.Class("p-4 space-y-4").Attributes([(UiStylesheet.DocumentAttribute, "")])[
        Div.Id("products-at")[
            Ui.Pillbox.Values(_picked).OnChange(values => _picked = values).Choices(Find)
        ],
        P.Id("picked")[string.Join(",", _picked)]
    ];
}
