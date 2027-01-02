using System.Globalization;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A combobox of several over 500 searched products that pages as its list scrolls (<c>ProductsPage</c> in tests/Rask.Ui.Sample, #1354),
///     in a real browser over the real socket, at a desktop's width and a phone's: the wheel and the End key reach the last
///     product, a search narrows the list and scrolling loads the rest of what it found, and a product of the third page is
///     picked. An app's product picker showed its first twenty and could not be scrolled past them. One journey on one
///     host: each walk at each width on a load of its own, as each starts from the list's first page.
/// </summary>
public sealed class PagedChoicesScrollTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Opener = "#products-at [data-slot=combobox-chips]";

    private const string Box = "#products-at [data-rask-list-window]";

    private const string Search = "#products-at input[role=combobox]";

    [Fact]
    public async Task A_paged_list_scrolls_to_its_last_product_narrows_to_a_search_and_picks_a_product_of_its_third_page()
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(PagedChoicesScrollTests), new() { ViewportSize = new() { Width = 1280, Height = 844 } });
        var page = session.Page;

        // The list open on a load of its own at `width`: every walk starts from its first page.
        async Task<ILocator> FreshListAsync(int width)
        {
            await page.SetViewportSizeAsync(width, 844);
            await page.GotoAsync(app.BaseUrl + "/products");
            await page.WaitForRask();
            await page.Locator(Search).ClickAsync();
            var box = page.Locator(Box);
            await Expect(Row(box, 1)).ToBeVisibleAsync();
            return box;
        }

        foreach (var width in new[] { 1280, 390 })
        {
            foreach (var how in new[] { "wheel", "end" })
            {
                await session.StepAsync($"at {width} px, the {how} alone loads page after page to the last product, which is picked", async () =>
                {
                    var box = await FreshListAsync(width);

                    await ToTheRowAsync(page, box, 500, how);

                    // At the end: the last product is in view with at most the list's padding under it, and every row drawn is as tall as the
                    // window counts it, so that the scrollbar and the rows agree.
                    var (gap, heights, counted) = await box.EvaluateAsync<double[]>(
                        """
                        box => {
                            const rows = [...box.querySelectorAll('[role=option]')];
                            const last = rows.at(-1).getBoundingClientRect(), b = box.getBoundingClientRect();
                            return [Math.round(b.top + box.clientTop + box.clientHeight - last.bottom), new Set(rows.map(r => Math.round(r.getBoundingClientRect().height))).size === 1 ? Math.round(rows[0].getBoundingClientRect().height) : -1, parseFloat(box.getAttribute('data-rask-list-window').split(' ')[0])];
                        }
                        """) is [var a, var h, var c] ? (a, h, c) : default;
                    Assert.InRange(gap, 0, 6);
                    Assert.Equal(counted, heights);
                    await Row(box, 500).ClickAsync();

                    await Expect(page.Locator("#picked")).ToHaveTextAsync("500");
                    Assert.Equal("500", await box.Locator("[role=option]").Last.GetAttributeAsync("aria-setsize"));
                });
            }

            await session.StepAsync($"at {width} px, a search narrows the list and scrolling loads the rest of what it found", async () =>
            {
                var box = await FreshListAsync(width);
                await page.Locator(Search).FillAsync("product 4");
                await Expect(Row(box, 400)).ToBeVisibleAsync();

                await ToTheRowAsync(page, box, 499, "wheel");

                Assert.EndsWith(" 100", await box.GetAttributeAsync("data-rask-list-window"), StringComparison.Ordinal);
                await Expect(Row(box, 399)).ToHaveCountAsync(0);
                Assert.Equal("100", await box.Locator("[role=option]").Last.GetAttributeAsync("aria-setsize"));
            });

            await session.StepAsync($"at {width} px, a product of the third page is picked", async () =>
            {
                var box = await FreshListAsync(width);

                await ToTheRowAsync(page, box, 125, "wheel");
                await Row(box, 125).ClickAsync();

                await Expect(page.Locator("#picked")).ToHaveTextAsync("125");
                await Expect(page.Locator(Opener)).ToContainTextAsync(NameOf(125));
            });
        }
    }

    private static string NameOf(int id) => "Product " + id.ToString("000", CultureInfo.InvariantCulture);

    private static ILocator Row(ILocator box, int id) => box.GetByRole(AriaRole.Option, new() { Name = NameOf(id) });

    // Scrolls the way a reader does until the row is in the box: each step that reaches the end of the rows here loads the
    // next page, and the box goes on from there.
    private static async Task ToTheRowAsync(IPage page, ILocator box, int id, string how)
    {
        var row = Row(box, id);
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

        Assert.True(await InSightAsync(box, row), NameOf(id) + " was never scrolled into the box");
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
