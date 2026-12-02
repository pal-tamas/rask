using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     <c>Ui.EditorDialog.In("edit")</c> on the UI tab (#1295): the editor over its list, opened by the query string — a
///     link, a typed address, Back — and closed with the list's own filters kept. One journey over one load of the page,
///     at the typed address that opens a record.
/// </summary>
public sealed class UiKitEditorDialogTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string Scope = "[data-testid='ui-editor-dialog']";
    private const string Dialog = Scope + " dialog";

    // The list, its search kept, with no editor open.
    private static readonly Regex ListWithSearchKept = new(@"/ui/editor-dialog/?\?q=o$");

    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_editor_opens_from_its_address_a_link_and_a_row_and_closes_by_its_cross_Back_and_Save_keeping_the_search() => RunAsync(async () =>
    {
        var dialog = Page.Locator(Dialog);
        var rows = Page.Locator(Scope + " #ued-suppliers tbody tr");

        await StepAsync("an address with the key opens the record it names", async () =>
        {
            // The docs page at an address of the reader's own: the query string is what opens the editor.
            await Page.GotoAsync($"{UiTab}/editor-dialog/?q=o&edit=2");
            await Expect(Page.Locator("main h1")).ToContainTextAsync("Editor dialog", new() { Timeout = 30_000 });
            await WaitForInteractiveAsync();

            await Expect(dialog).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(dialog.Locator("h2")).ToHaveTextAsync("Edit supplier");
            await Expect(dialog.GetByLabel("Name")).ToHaveValueAsync("Bothman & Sons");
            // Back to the bare list, where the steps that follow start.
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Close modal" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync(new() { Timeout = 10_000 });
            await Expect(Page).ToHaveURLAsync(ListWithSearchKept);
        });

        await StepAsync("New opens it over the list, and the cross closes it with the search kept", async () =>
        {
            var add = Page.Locator(Scope + " a[data-ui-button]", new() { HasText = "New supplier" });
            await add.ScrollIntoViewIfNeededAsync();

            await add.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(dialog.Locator("h2")).ToHaveTextAsync("New supplier");
            await Expect(Page).ToHaveURLAsync(new Regex(@"\?q=o&edit=new$"));
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Close modal" }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync(new() { Timeout = 10_000 });
            await Expect(Page).ToHaveURLAsync(ListWithSearchKept);
            await Expect(Page.Locator(Scope + " input[placeholder='Search suppliers']")).ToHaveValueAsync("o");
        });

        await StepAsync("Back closes the dialog the row's Edit opened", async () =>
        {
            var levin = rows.Filter(new() { HasText = "Levin Oil" });
            await levin.ScrollIntoViewIfNeededAsync();

            await EditAsync(levin);
            await Expect(dialog).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(dialog.GetByLabel("Name")).ToHaveValueAsync("Levin Oil");
            await Page.GoBackAsync();

            await Expect(dialog).ToBeHiddenAsync(new() { Timeout = 10_000 });
            await Expect(Page).ToHaveURLAsync(ListWithSearchKept);
        });

        await StepAsync("a save closes it and the list shows the record as saved", async () =>
        {
            var geidt = rows.Filter(new() { HasText = "Geidt Logistics" });
            await geidt.ScrollIntoViewIfNeededAsync();

            await EditAsync(geidt);
            await Expect(dialog).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await dialog.GetByLabel("City").FillAsync("Lisbon");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync(new() { Timeout = 10_000 });
            await Expect(geidt).ToContainTextAsync("Lisbon");
            await Expect(Page).ToHaveURLAsync(ListWithSearchKept);
        });

        await StepAsync("a wide one is a sheet as wide as the screen allows", async () =>
        {
            await Page.SetViewportSizeAsync(1280, 800);
            var sheet = Page.Locator("[data-testid='ui-editor-dialog-wide'] dialog");
            var open = Page.Locator("[data-testid='ui-editor-dialog-wide'] a[data-ui-button]", new() { HasText = "New delivery" });
            await open.ScrollIntoViewIfNeededAsync();

            await open.ClickAsync();
            await Expect(sheet).ToBeVisibleAsync(new() { Timeout = 10_000 });
            // The flyout slides in from the right: measured mid-slide it stands short of the edge.
            // Wait for its own finite transitions (not a spinner's endless one inside it), then for it to hold still.
            await sheet.EvaluateAsync(
                """
                async el => {
                    await Promise.all(el.getAnimations().filter(a => a.effect?.getTiming().iterations !== Infinity).map(a => a.finished));
                    await new Promise(done => {
                        let last;
                        const step = () => { const x = el.getBoundingClientRect().x; if (x === last) done(); else { last = x; requestAnimationFrame(step); } };
                        requestAnimationFrame(step);
                    });
                }
                """);
            var box = await sheet.BoundingBoxAsync();

            Assert.NotNull(box);
            Assert.True(box.Width >= 1200, $"the sheet is {box.Width}px wide on a 1280px screen");
            Assert.True(Math.Abs(box.X + box.Width - 1280) < 20, $"the sheet does not stand against the right edge: x={box.X}");
            await Expect(dialog).ToBeHiddenAsync();
            // Shut, so the next step opens the small editor alone.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(sheet).ToBeHiddenAsync(new() { Timeout = 10_000 });
        });

        // An app's small editor (2026-11) on a phone: the box takes nearly the whole width, and the page behind it never
        // scrolls sideways.
        await StepAsync("a small editor on a phone takes nearly the whole width and the page never scrolls sideways", async () =>
        {
            await Page.SetViewportSizeAsync(390, 844);
            var bothman = rows.Filter(new() { HasText = "Bothman" });
            await bothman.ScrollIntoViewIfNeededAsync();

            await EditAsync(bothman);
            await Expect(dialog).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await dialog.EvaluateAsync(
                """
                async el => {
                    await Promise.all(el.getAnimations().filter(a => a.effect?.getTiming().iterations !== Infinity).map(a => a.finished));
                    await new Promise(done => {
                        let last;
                        const step = () => { const w = el.getBoundingClientRect().width; if (w === last) done(); else { last = w; requestAnimationFrame(step); } };
                        requestAnimationFrame(step);
                    });
                }
                """);
            var box = await dialog.BoundingBoxAsync();
            var page = await Page.EvaluateAsync<double[]>("() => [document.documentElement.scrollWidth, document.documentElement.clientWidth, window.innerWidth]");

            Assert.NotNull(box);
            Assert.True(box.Width >= 0.9 * page[2], $"the editor is {box.Width}px wide on a {page[2]}px phone");
            Assert.True(box.X >= 0 && box.X + box.Width <= page[2], $"the editor stands outside the screen: x={box.X}, width={box.Width}");
            Assert.True(page[0] <= page[1], $"the page scrolls sideways on a phone: {page[0]} > {page[1]}");
        });
    });

    // A row opens its editor from its ⋯ menu's Edit, a link to the list's own address with the key set.
    private static async Task EditAsync(ILocator row)
    {
        await row.GetByRole(AriaRole.Button, new() { Name = "Actions" }).ClickAsync();
        await row.GetByRole(AriaRole.Menuitem, new() { Name = "Edit" }).ClickAsync();
    }
}
