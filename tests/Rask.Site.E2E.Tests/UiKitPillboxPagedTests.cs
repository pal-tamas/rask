using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The pillbox page's 500 products that page as the list scrolls (<c>.Choices((typed, page) =&gt; …)</c>, #1354), in the
///     browser-WASM site at a desktop's width and a phone's: the wheel and the End key reach the last product, a search
///     narrows the list and scrolling loads the rest of what it found, and a product of the third page is picked. One
///     journey per width over one load of the page.
/// </summary>
public sealed class UiKitPillboxPagedTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    private ILocator Scope => Page.Locator("[data-testid='ui-pillbox-paged']");

    private ILocator Box => Scope.Locator("[data-rask-list-window]");

    private ILocator State => Page.Locator("[data-testid='ui-pillbox-paged-state']");

    private ILocator Search => Scope.Locator("[data-ui-pillbox-search] input");

    private static string NameOf(int id) => "Product " + id.ToString("000", System.Globalization.CultureInfo.InvariantCulture);

    // The width, and how the reader scrolls where the journey leaves it to them: the wheel at both widths, the End key at
    // a desktop's (the key is the same at any width; the wheel is what the phone's narrower box is scrolled with).
    [Theory]
    [InlineData(1280, "end")]
    [InlineData(390, "wheel")]
    public Task Scrolling_loads_page_after_page_of_products_and_of_a_search_and_picks_from_the_third_and_the_last(int width, string how) => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(width, 844);
        await OpenUiPageAsync("pillbox", "Pillbox");
        await Page.Locator("#ui-pillbox-paged").ClickAsync();
        await Expect(Box).ToBeVisibleAsync();
        await Expect(Box.Locator("[title='" + NameOf(1) + "']")).ToBeVisibleAsync();

        // First, while nothing is picked: a picked product stays in the list whatever the search finds.
        await StepAsync("a search narrows the list and scrolling loads the rest of what it found", async () =>
        {
            await Search.FillAsync("product 4");
            await Expect(Box.Locator("[title='" + NameOf(400) + "']")).ToBeVisibleAsync();

            await ToTheRowAsync(NameOf(499), how);

            Assert.EndsWith(" 100", await Box.GetAttributeAsync("data-rask-list-window"), StringComparison.Ordinal);
            Assert.Equal("100", await Box.Locator("[role=option]").Last.GetAttributeAsync("aria-setsize"));
        });

        await StepAsync("a product of the third page is picked", async () =>
        {
            // The whole list again: the search emptied, and its 500 counted.
            await Search.FillAsync("");
            await Expect(Box).ToHaveAttributeAsync("data-rask-list-window", new Regex(" 500$"));

            await ToTheRowAsync(NameOf(125), "wheel");
            await Box.Locator("[title='" + NameOf(125) + "']").ClickAsync();

            await Expect(State).ToHaveTextAsync("Products: 125.");
            await Expect(Scope.Locator("[data-ui-pillbox-trigger]")).ToContainTextAsync(NameOf(125));
        });

        await StepAsync("scrolling alone loads page after page to the last product and picks it", async () =>
        {
            await OpenAsync();

            await ToTheRowAsync(NameOf(500), how);
            await Box.Locator("[title='" + NameOf(500) + "']").ClickAsync();

            await Expect(State).ToHaveTextAsync("Products: 125, 500.");
            Assert.Equal("500", await Box.Locator("[role=option]").Last.GetAttributeAsync("aria-setsize"));
        });
    });

    // The list again, open where a pick left it, or opened if the pick shut it; the End key is read from the search field.
    private async Task OpenAsync()
    {
        if (!await Box.IsVisibleAsync())
        {
            await Page.Locator("#ui-pillbox-paged").ClickAsync();
            await Expect(Box).ToBeVisibleAsync();
        }

        await Search.FocusAsync();
    }

    // Scrolls the way a reader does until the row is in the box: a step that reaches the end of the rows here loads the
    // next page, and the box goes on from there.
    private async Task ToTheRowAsync(string name, string how)
    {
        var row = Box.Locator("[title='" + name + "']");
        if (how == "wheel")
        {
            await Box.HoverAsync();
        }

        for (var i = 0; i < 400 && !await InSightAsync(row); i++)
        {
            if (how == "wheel")
            {
                // Less than the box is tall, so no row is scrolled past unseen.
                await Page.Mouse.WheelAsync(0, 200);
            }
            else
            {
                await Page.Keyboard.PressAsync("End");
            }

            await Page.WaitForTimeoutAsync(60);
        }

        Assert.True(await InSightAsync(row), name + " was never scrolled into the box");
    }

    private static async Task<bool> InSightAsync(ILocator row) =>
        await row.CountAsync() == 1 && await row.EvaluateAsync<bool>(
            """
            (row) => {
                const box = row.closest('[data-rask-list-window]'), at = row.getBoundingClientRect(), b = box.getBoundingClientRect();
                return at.top >= b.top - 1 && at.bottom <= b.bottom + 1;
            }
            """);
}
