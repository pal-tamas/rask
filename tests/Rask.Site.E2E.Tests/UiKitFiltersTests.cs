using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's filters on the running site, in the browser's own WebAssembly app: the panel opened by its button,
///     a pick that moves the address and arrives as a badge, and the badges taken off again — one journey over one
///     load of the page on a desktop, one on a phone, and the lazy modal on its own page.
/// </summary>
/// <remarks>
///     What a badge renders — a long one's whole words in its title, a filter of many names counted with every name in
///     its tooltip and no title — is <c>Rask.Old.Tests</c>' <c>UiFiltersTests</c>.
/// </remarks>
public sealed class UiKitFiltersTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string Panel = "[data-testid='ui-filters'] dialog[data-ui-flyout]";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task On_a_desktop_a_pick_moves_the_address_long_names_keep_the_header_in_the_page_and_a_range_is_one_badge() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenUiPageAsync("filters", "Filters");

        await StepAsync("a pick in the panel moves the address and its badge takes it off again", async () =>
        {
            var example = Page.Locator("[data-testid='ui-filters']");
            var rows = example.Locator("[data-rask-skeleton] tbody tr:not(:has([data-ui-skeleton-line]))");
            await example.ScrollIntoViewIfNeededAsync();
            await Expect(rows).ToHaveCountAsync(5);

            await example.Locator("[data-ui-filters] [data-ui-modal-trigger] button").ClickAsync();
            await Page.Locator(Panel + " [data-ui-select-button]").First.ClickAsync();
            await Page.Locator(Panel + " [data-ui-option]").Filter(new() { HasTextString = "Grace Hopper" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex(@"driver=grace"));
            await Page.Locator(Panel + " button").Filter(new() { HasTextString = "Close" }).ClickAsync();

            await Expect(example.Locator("[data-ui-filters-badges] [data-ui-badge]")).ToHaveTextAsync("Driver: Grace Hopper");
            await Expect(rows).ToHaveCountAsync(2);

            await example.Locator("[aria-label='Remove filter Driver']").ClickAsync();

            await Expect(example.Locator("[data-ui-filters-badges]")).ToHaveCountAsync(0);
            await Expect(rows).ToHaveCountAsync(5);
            Assert.DoesNotContain("driver=", Page.Url, StringComparison.Ordinal);
        });

        await StepAsync("long and many names keep the header in the page", () => AssertLongAndManyNamesAsync(phone: false));

        await StepAsync("a range typed in the panel is one badge whose cross takes both ends off", AssertRangeAsync);
    });

    [Fact]
    public Task On_a_phone_long_and_many_names_keep_the_header_in_the_page_and_a_range_is_one_badge() => RunAsync(() => OnAPhoneAsync(async () =>
    {
        await OpenUiPageAsync("filters", "Filters");

        await StepAsync("long and many names keep the header in the page, and a tap shows the names", () => AssertLongAndManyNamesAsync(phone: true));

        await StepAsync("a range typed in the panel is one badge whose cross takes both ends off", AssertRangeAsync);
    }));

    [Fact]
    public Task A_lazy_modal_holds_nothing_until_it_opens() => RunAsync(async () =>
    {
        await OpenUiPageAsync("modal", "Modal");

        await StepAsync("the lazy modal's form is drawn only once it opens", async () =>
        {
            var example = Page.Locator("[data-testid='ui-modal-lazy']");
            await example.ScrollIntoViewIfNeededAsync();
            await Expect(example.Locator("dialog [data-ui-input]")).ToHaveCountAsync(0);

            await example.Locator("button").Filter(new() { HasTextString = "Edit profile" }).ClickAsync();

            await Expect(example.Locator("dialog[open] [data-ui-input]")).ToBeVisibleAsync();
        });
    });

    // The "Many names, long words" example: no sideways scroll, the route's words cut off, the header's three buttons
    // one height, the vans' tooltip (hover, or a tap on a phone) wrapped and kept on the screen, and a cross that still
    // takes the cut-off badge off.
    private async Task AssertLongAndManyNamesAsync(bool phone)
    {
        var example = Page.Locator("[data-testid='ui-filters-long']");
        await example.ScrollIntoViewIfNeededAsync();
        var route = example.Locator("[data-ui-filters-badges] [data-ui-badge][title]");
        var vans = example.Locator("[data-ui-filters-badges] > [data-ui-tooltip]");
        await Expect(route).ToHaveCountAsync(1);

        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - innerWidth");
        var cut = await route.Locator("span").EvaluateAsync<bool>("s => s.scrollWidth > s.clientWidth");
        var heights = await example.EvaluateAsync<double[]>(
            "e => [e.querySelector('[data-ui-filters] [data-ui-modal-trigger] button'), e.querySelector('[data-ui-dropdown] button'), e.querySelector('[data-ui-toggle]')].map(b => b.getBoundingClientRect().height)");

        Assert.True(overflow <= 0, $"the page scrolls {overflow}px sideways");
        Assert.True(cut, "the route's words are not cut off");
        Assert.Equal([40d, 40d, 40d], heights);

        var words = vans.Locator("[data-ui-badge] > span");
        if (phone)
        {
            await words.TapAsync();
        }
        else
        {
            await words.HoverAsync();
        }

        var tooltip = vans.Locator("[data-ui-tooltip-content]");
        await Expect(tooltip).ToBeVisibleAsync();
        var box = await tooltip.EvaluateAsync<double[]>("t => { const r = t.getBoundingClientRect(); return [r.left, r.right, r.width, innerWidth, r.height]; }");
        Assert.True(box[0] >= 0 && box[1] <= box[3], $"the tooltip runs off the screen: {box[0]}..{box[1]} of {box[3]}");
        Assert.True(box[2] < box[3] - 20 && box[4] > 40, $"the tooltip is {box[2]} x {box[4]}px, not wrapped");

        await route.Locator("[data-ui-badge-close]").ClickAsync();

        await Expect(route).ToHaveCountAsync(0);
    }

    // The "A range" example: both ends typed side by side in the panel, each moving the address under its own key, one
    // badge saying them in the reader's grouping, the page never wider than the screen, and the cross taking both off.
    private async Task AssertRangeAsync()
    {
        var example = Page.Locator("[data-testid='ui-filters-range']");
        await example.ScrollIntoViewIfNeededAsync();
        await example.Locator("[data-ui-filters] [data-ui-modal-trigger] button").ClickAsync();
        var panel = example.Locator("dialog[data-ui-flyout]");

        await panel.Locator("input[aria-label='From']").FillAsync("5000");
        await Expect(Page).ToHaveURLAsync(new Regex(@"weightFrom=5000"));
        await panel.Locator("input[aria-label='To']").FillAsync("8000");
        await Expect(Page).ToHaveURLAsync(new Regex(@"weightTo=8000"));
        var ends = await panel.Locator("fieldset input").EvaluateAllAsync<double[]>(
            "inputs => inputs.map(i => i.getBoundingClientRect().top)");
        await panel.Locator("button").Filter(new() { HasTextString = "Close" }).ClickAsync();

        var badge = example.Locator("[data-ui-filters-badges] [data-ui-badge]");
        await Expect(badge).ToHaveTextAsync("Weight: 5,000 – 8,000");
        await Expect(example).ToContainTextAsync("DEF-456, GHK-789");
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - innerWidth");
        Assert.Equal(ends[0], ends[1]);
        Assert.True(overflow <= 0, $"the page scrolls {overflow}px sideways");

        await example.Locator("[aria-label='Remove filter Weight']").ClickAsync();

        await Expect(example.Locator("[data-ui-filters-badges]")).ToHaveCountAsync(0);
        Assert.DoesNotContain("weightFrom=", Page.Url, StringComparison.Ordinal);
        Assert.DoesNotContain("weightTo=", Page.Url, StringComparison.Ordinal);
    }
}
