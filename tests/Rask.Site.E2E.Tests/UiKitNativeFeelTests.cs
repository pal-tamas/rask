using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's NATIVE FEEL (owner, 2026-11-02) on the showcase, on a desktop and on a phone: a control selects no
///     text and waits for no second tap, the page's content stays text, a picture that is chrome does not drag, an
///     overlay keeps its scroll, and no field is small enough for iOS to zoom the page into it on a tap.
/// </summary>
/// <remarks>
///     Two journeys, a desktop's and a phone's, each opening every page it reads once.
/// </remarks>
public sealed class UiKitNativeFeelTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // Each part a reader types into, by its page: the first one there, which is each page's default size.
    private static readonly (string Slug, string Heading, string Selector)[] Fields =
    [
        ("input", "Input", "[data-ui-input] input:not([type=hidden])"),
        ("textarea", "Textarea", "textarea"),
        ("select", "Select", "select, [data-ui-select-button]"),
        ("otp-input", "OTP input", "[data-ui-otp-input]"),
        ("phone", "Phone", "[data-ui-phone-input]"),
        ("date-picker", "Date picker", "[data-ui-date-picker-button]"),
        ("time-picker", "Time picker", "[data-ui-time-picker-button]"),
        ("autocomplete", "Autocomplete", "main input[role='combobox']"),
        ("editor", "Rich text editor", "[contenteditable='true']"),
        ("command", "Command palette", "[data-ui-command-input] input"),
    ];

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task On_a_desktop_a_control_selects_nothing_the_content_stays_text_chrome_does_not_drag_and_fields_are_fourteen_pixels() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(1920, 1080);

        await StepAsync("on the button page a control selects nothing, a drag across a group selects nothing, and code stays text", async () =>
        {
            await OpenUiPageAsync("button", "Button");
            await AssertChromeAsync("[data-ui-button]");
            await AssertChromeAsync("[data-ui-sidebar-toggle]");
            await AssertContentAsync("main pre code");
            var group = Page.Locator("[data-ui-button-group]").First;
            await group.ScrollIntoViewIfNeededAsync();
            var buttons = group.Locator("[data-ui-button]");
            var first = (await buttons.First.BoundingBoxAsync())!;
            var last = (await buttons.Last.BoundingBoxAsync())!;

            await Page.EvaluateAsync("() => getSelection().removeAllRanges()");
            await Page.Mouse.MoveAsync(first.X + 4, first.Y + (first.Height / 2));
            await Page.Mouse.DownAsync();
            await Page.Mouse.MoveAsync(last.X + last.Width - 4, last.Y + (last.Height / 2), new MouseMoveOptions { Steps = 8 });
            await Page.Mouse.UpAsync();

            Assert.True(await buttons.CountAsync() > 1);
            Assert.Equal("", (await Page.EvaluateAsync<string>("() => getSelection().toString()")).Trim());
        });

        await StepAsync("a tab, a navlist item and a menu row select nothing and wait for no second tap", () =>
            AssertChromePagesAsync());

        await StepAsync("a table's cell stays text, and a triple click selects its text", async () =>
        {
            await OpenUiPageAsync("table", "Table");
            await AssertContentAsync("[data-ui-cell]");
            var cell = Page.Locator("[data-ui-cell]").First;
            await cell.ScrollIntoViewIfNeededAsync();
            var text = (await cell.InnerTextAsync()).Trim();

            await cell.ClickAsync(new LocatorClickOptions { ClickCount = 3 });
            var selected = await Page.EvaluateAsync<string>("() => getSelection().toString()");

            Assert.NotEqual("", text);
            Assert.Contains(text, selected, StringComparison.Ordinal);
        });

        await StepAsync("text and a heading stay text, and a toast's words are text while its button is not", () =>
            AssertContentPagesAsync());

        await StepAsync("a modal keeps its scroll", async () =>
        {
            await OpenUiPageAsync("modal", "Modal");

            Assert.Equal("contain", await Style("[data-ui-modal] > dialog", "overscrollBehaviorY"));
        });

        await StepAsync("an avatar's picture does not drag", async () =>
        {
            await OpenUiPageAsync("avatar", "Avatar");

            Assert.Equal("false", await Page.Locator("[data-ui-avatar] img").First.GetAttributeAsync("draggable"));
            Assert.Equal("none", await Style("[data-ui-avatar] img", "webkitUserDrag"));
        });

        await StepAsync("a brand's picture does not drag, and its link is left as it is", async () =>
        {
            await OpenUiPageAsync("brand", "Brand");

            Assert.Equal("false", await Page.Locator("[data-ui-brand] img").First.GetAttributeAsync("draggable"));
            Assert.Null(await Page.Locator("[data-ui-brand]").First.GetAttributeAsync("draggable"));
        });

        await StepAsync("every field is drawn at fourteen pixels", async () =>
        {
            var sizes = await FieldSizesAsync();

            Assert.All(sizes, size => Assert.True(size.Px == 14, $"{size.Slug}: {size.Px}px at 1920"));
        });
    });

    [Fact]
    public Task On_a_phone_a_control_selects_nothing_the_content_stays_text_and_no_field_is_small_enough_for_ios_to_zoom_into() => RunAsync(async () =>
    {
        await OnAPhoneAsync(async () =>
        {
            await StepAsync("a button and the sidebar's toggle select nothing and wait for no second tap, and code stays text", async () =>
            {
                await OpenUiPageAsync("button", "Button");

                await AssertChromeAsync("[data-ui-button]");
                await AssertChromeAsync("[data-ui-sidebar-toggle]");
                await AssertContentAsync("main pre code");
            });

            await StepAsync("a tab, a navlist item and a menu row select nothing and wait for no second tap", () =>
                AssertChromePagesAsync());

            await StepAsync("a table's cell stays text", async () =>
            {
                await OpenUiPageAsync("table", "Table");

                await AssertContentAsync("[data-ui-cell]");
            });

            await StepAsync("text and a heading stay text, and a toast's words are text while its button is not", () =>
                AssertContentPagesAsync());

            await StepAsync("no field is small enough for iOS to zoom into", async () =>
            {
                var sizes = await FieldSizesAsync();

                Assert.Equal(Fields.Length, sizes.Count);
                Assert.All(sizes, size => Assert.True(size.Px >= 16, $"{size.Slug}: {size.Px}px at 390"));
            });
        });
    });

    private async Task AssertChromePagesAsync()
    {
        foreach (var (slug, heading, selector) in new[]
                 {
                     ("tabs", "Tabs", "[data-ui-tab]"),
                     ("navlist", "Navlist", "[data-ui-navlist-item]"),
                     ("dropdown", "Dropdown", "[role^='menuitem']"),
                 })
        {
            await OpenUiPageAsync(slug, heading);
            await AssertChromeAsync(selector);
        }
    }

    private async Task AssertContentPagesAsync()
    {
        await OpenUiPageAsync("text", "Text");
        await AssertContentAsync("[data-ui-text]");
        await OpenUiPageAsync("heading", "Heading");
        await AssertContentAsync("[data-ui-heading]");

        await OpenUiPageAsync("toast", "Toast");
        await Page.Locator("#toast-success").ClickAsync();
        var toast = "[data-ui-toast] > [data-ui-toast-dialog]";
        await Expect(Page.Locator(toast)).ToContainTextAsync("Post created", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });

        Assert.NotEqual("none", await Style(toast, "userSelect"));
        Assert.Equal("none", await Style(toast + " button", "userSelect"));
    }

    // A control: no text selection, and no wait for a second tap.
    private async Task AssertChromeAsync(string selector)
    {
        Assert.Equal("none", await Style(selector, "userSelect"));
        Assert.Equal("manipulation", await Style(selector, "touchAction"));
    }

    // The page's content: selectable text, and the browser's own gestures.
    private async Task AssertContentAsync(string selector)
    {
        Assert.NotEqual("none", await Style(selector, "userSelect"));
        Assert.Equal("auto", await Style(selector, "touchAction"));
    }

    private async Task<List<(string Slug, double Px)>> FieldSizesAsync()
    {
        var sizes = new List<(string, double)>();
        foreach (var (slug, heading, selector) in Fields)
        {
            await OpenUiPageAsync(slug, heading);
            var size = await Style(selector, "fontSize");
            sizes.Add((slug, double.Parse(size.Replace("px", "", StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture)));
        }

        return sizes;
    }

    // The computed value of `property` on the first element `selector` matches.
    private async Task<string> Style(string selector, string property)
    {
        var element = Page.Locator(selector).First;
        await Expect(element).ToBeAttachedAsync(new LocatorAssertionsToBeAttachedOptions { Timeout = 15_000 });
        return await element.EvaluateAsync<string>("(el, key) => getComputedStyle(el)[key]", property);
    }
}
