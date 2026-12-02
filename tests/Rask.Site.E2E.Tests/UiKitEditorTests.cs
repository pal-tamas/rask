using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's rich text editor, in a browser: the engine arriving only when an editor is on the page, the
///     value crossing to C# and back, and a re-render leaving what was typed alone. One journey: the docs page first,
///     then one load of the editor page.
/// </summary>
public sealed class UiKitEditorTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string Engine = "rask-ui-editor.js";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    private ILocator Editors => Page.Locator("main [data-ui-editor]");

    private ILocator Value => Page.Locator("[data-testid='ui-editor-value']");

    [Fact]
    public Task The_editor_arrives_with_its_page_carries_typing_toolbar_and_markdown_to_csharp_and_keeps_its_panels_inside_the_screen() => RunAsync(async () =>
    {
        var fetched = new List<string>();
        Page.Request += (_, request) =>
        {
            if (request.Url.Contains(Engine, StringComparison.Ordinal))
            {
                fetched.Add(request.Url);
            }
        };
        var editor = Editors.First;
        var area = editor.Locator("[data-slot='content']");
        var link = editor.Locator("[data-editor='link'] button:not([data-editor])");
        var linkPanel = editor.Locator("[data-editor='link'] > [popover]");
        var url = editor.Locator("[data-editor='link:url']");

        await StepAsync("the engine is fetched once, and only by a page that draws an editor", async () =>
        {
            await Page.GotoAsync(Docs);
            await Expect(Page.Locator(".side-nav a.side-nav-link[aria-current='page']").First).ToBeVisibleAsync(
                new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });
            var before = fetched.Count;

            await OpenAsync();

            Assert.Equal(0, before);
            Assert.Single(fetched);
            Assert.Contains("?v=", fetched[0], StringComparison.Ordinal);
            await Expect(Editors).ToHaveCountAsync(8);
        });

        await StepAsync("typing and the toolbar change the bound value, which the page shows as text", async () =>
        {
            await Expect(Value).ToContainTextAsync("<h3>What's changed</h3>");

            await area.ClickAsync();
            await Page.Keyboard.PressAsync("ControlOrMeta+a");
            await Page.Keyboard.TypeAsync("Hello");
            await Expect(Value).ToHaveTextAsync("<p>Hello</p>");
            await Page.Keyboard.PressAsync("ControlOrMeta+a");
            await editor.Locator("[data-editor='bold']").ClickAsync();

            await Expect(Value).ToHaveTextAsync("<p><strong>Hello</strong></p>");
            await Expect(editor.Locator("[data-editor='bold']")).ToHaveAttributeAsync("aria-pressed", "true");
            await Expect(area).ToBeFocusedAsync();
            // The reader's HTML is shown, never run: the <pre> holds text and no element of theirs.
            await Expect(Value.Locator("strong")).ToHaveCountAsync(0);
            await Page.Keyboard.PressAsync("ControlOrMeta+a");
            await Page.Keyboard.PressAsync("Backspace");
            await Expect(Value).ToHaveTextAsync("(empty)");
        });

        await StepAsync("markdown rules, the heading list and the link panel shape the document", async () =>
        {
            await area.ClickAsync();
            await Page.Keyboard.PressAsync("ControlOrMeta+a");
            await Page.Keyboard.TypeAsync("# Title");
            await Expect(Value).ToHaveTextAsync("<h1>Title</h1>");
            await editor.Locator("[data-editor='heading'] button").ClickAsync();
            await Expect(editor.Locator("[data-editor='heading'] [role='listbox']")).ToBeVisibleAsync();
            await editor.Locator("[data-editor='heading'] [role='option'][data-value='heading2']").ClickAsync();
            await Expect(Value).ToHaveTextAsync("<h2>Title</h2>");
            await Page.Keyboard.PressAsync("ControlOrMeta+a");
            await link.ClickAsync();
            await Expect(url).ToBeFocusedAsync();
            await Page.Keyboard.TypeAsync("https://rask.sh");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(Value).ToHaveTextAsync(
                "<h2><a target=\"_blank\" rel=\"noopener noreferrer nofollow\" href=\"https://rask.sh\">Title</a></h2>");
            await Expect(linkPanel).ToBeHiddenAsync();
            await link.ClickAsync();
            await editor.Locator("[data-editor='link:unlink']").ClickAsync();
            await Expect(Value).ToHaveTextAsync("<h2>Title</h2>");
            // The link panel shut, whether the unlink shut it or this Escape did, for the step that opens it afresh.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(linkPanel).ToBeHiddenAsync();
        });

        await StepAsync("Escape in the link panel gives focus back to the button a mouse or a key pressed", async () =>
        {
            await area.ClickAsync();

            await link.ClickAsync();
            await Expect(url).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("Escape");
            await Expect(link).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(url).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("Escape");

            await Expect(linkPanel).ToBeHiddenAsync();
            await Expect(link).ToBeFocusedAsync();
        });

        await StepAsync("a button of the app's own runs C#, and the render it causes leaves the typing alone", async () =>
        {
            var composed = Page.Locator("[data-testid='ui-editor-custom'] [data-ui-editor]");
            var typed = composed.Locator("[data-slot='content']");

            await typed.ClickAsync();
            await Page.Keyboard.TypeAsync("Still here");
            await composed.Locator("[role='toolbar'] button").Last.ClickAsync();

            await Expect(Page.Locator("[data-testid='ui-editor-copied']")).ToContainTextAsync("Copied ");
            await Expect(typed).ToHaveTextAsync("Still here");
            await Expect(typed).ToHaveAttributeAsync("contenteditable", "true");
            // The placeholder is the sheet's, drawn from the paragraph the engine marks: an untouched editor shows it.
            var untouched = Page.Locator("[data-testid='ui-editor-toolbar'] [data-slot='content'] p");
            Assert.Equal(
                "\"Write something...\"",
                await untouched.EvaluateAsync<string>("p => getComputedStyle(p, '::before').content"));
        });

        await StepAsync("a disabled editor cannot be typed into and its toolbar is off", async () =>
        {
            var disabled = Page.Locator("[data-testid='ui-editor-disabled'] [data-ui-editor]");
            var readOnly = disabled.Locator("[data-slot='content']");

            // Read after the engine mounted it: the engine, not the first paint, decides what stays editable and enabled.
            await Expect(readOnly).ToHaveAttributeAsync("contenteditable", "false");
            await Expect(readOnly).ToHaveTextAsync("This one is read-only.");
            await Expect(disabled.Locator("[data-editor='bold']")).ToBeDisabledAsync();
            await Expect(disabled.Locator("[data-editor='heading'] button")).ToBeDisabledAsync();
        });

        await StepAsync("on a phone the link panel is shifted along to stay 5px inside the screen", async () =>
        {
            // The panel is placed when it opens, so a resize needs no reload.
            await Page.SetViewportSizeAsync(390, 844);

            await area.ClickAsync();
            await link.ClickAsync();
            await Expect(linkPanel).ToBeVisibleAsync();
            var box = await linkPanel.BoundingBoxAsync();
            var screen = await Page.EvaluateAsync<double>("() => document.documentElement.clientWidth");

            Assert.NotNull(box);
            Assert.Equal(screen - 5, box.X + box.Width, 0.5);
        });
    });

    private async Task OpenAsync()
    {
        await OpenUiPageAsync("editor", "Rich text editor");

        // Mounted: the engine has replaced the first paint with its editable surface.
        await Expect(Editors.First.Locator("[data-slot='content'][contenteditable]")).ToBeVisibleAsync(
            new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });
        await Expect(Page.Locator("main [data-slot='content'][contenteditable]")).ToHaveCountAsync(
            8, new LocatorAssertionsToHaveCountOptions { Timeout = 30_000 });
    }
}
