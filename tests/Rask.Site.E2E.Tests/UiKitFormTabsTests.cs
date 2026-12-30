using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     <c>Ui.FormTabs</c> on the UI tab: a red count on each tab for the invalid fields it holds, the first such tab
///     opened by every refused save, the counts following each correction the next save carries, and the save going
///     through once all are made — a journey on a desktop and one on a phone, each over one load of the page.
/// </summary>
/// <remarks>
///     What the tabs render — no count before a save, the count's red badge and its sentence for a screen reader — is
///     <c>Rask.Old.Tests</c>' <c>UiFormTabsTests</c>.
/// </remarks>
public sealed class UiKitFormTabsTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_refused_save_keeps_a_reader_who_moved_on_counts_each_tabs_fields_and_the_next_save_carries_each_correction() => RunAsync(async () =>
    {
        await OpenUiPageAsync("form-tabs", "Form tabs");
        var scope = Page.Locator("[data-testid='ui-form-tabs']");
        var details = scope.GetByRole(AriaRole.Tab, new() { Name = "Details" });
        var address = scope.GetByRole(AriaRole.Tab, new() { Name = "Address" });
        var notes = scope.GetByRole(AriaRole.Tab, new() { Name = "Notes" });
        await scope.ScrollIntoViewIfNeededAsync();

        // First, while the form is still untouched and every field is empty: a later save would find it valid.
        await StepAsync("a reader who moves on before the refusal is drawn keeps their place", async () =>
        {
            var elsewhere = Page.Locator("#elsewhere");

            // The press, and the reader moving to a field outside the form in the same moment, before .NET has
            // answered. The field is the runtime's to leave alone (data-rask-managed), so no render takes it away.
            await scope.Locator("#uft-save").EvaluateAsync(
                "b => { const i = document.createElement('input'); i.id = 'elsewhere'; i.setAttribute('data-rask-managed', ''); document.body.appendChild(i); b.click(); i.focus(); }");
            await Expect(details).ToHaveAttributeAsync("aria-selected", "true", new() { Timeout = 10_000 });
            await Expect(scope.Locator("#uft-email")).ToHaveAttributeAsync("aria-invalid", "true");
            await Page.WaitForTimeoutAsync(300);

            await Expect(elsewhere).ToBeFocusedAsync();
            await Expect(scope.Locator("#uft-email")).Not.ToBeFocusedAsync();
        });

        await StepAsync("a refused save from another tab opens the first failing one, focuses its field and counts each tab's fields", async () =>
        {
            await notes.ClickAsync();
            await Expect(notes).ToHaveAttributeAsync("aria-selected", "true");

            await scope.Locator("#uft-save").ClickAsync();

            await Expect(details).ToHaveAttributeAsync("aria-selected", "true", new() { Timeout = 10_000 });
            await Expect(scope.Locator("#uft-email")).ToBeFocusedAsync();
            await Expect(details.Locator("[data-ui-form-tab-count]")).ToHaveAttributeAsync("data-ui-form-tab-count", "1");
            await Expect(address.Locator("[data-ui-form-tab-count]")).ToHaveAttributeAsync("data-ui-form-tab-count", "2");
        });

        await StepAsync("the next save carries a correction: its tab's count goes and the next failing tab opens", async () =>
        {
            await scope.Locator("#uft-email").FillAsync("ops@aminoff.example");
            await scope.Locator("#uft-save").ClickAsync();

            await Expect(address).ToHaveAttributeAsync("aria-selected", "true", new() { Timeout = 10_000 });
            await Expect(scope.Locator("#uft-street")).ToBeFocusedAsync();
            await Expect(details.Locator("[data-ui-form-tab-count]")).ToHaveCountAsync(0);
            await Expect(address.Locator("[data-ui-form-tab-count]")).ToHaveAttributeAsync("data-ui-form-tab-count", "2");
        });

        await StepAsync("once every field is corrected the save goes through and no tab carries a count", async () =>
        {
            await scope.Locator("#uft-street").FillAsync("Storgata 1");
            await scope.Locator("#uft-city").FillAsync("Oslo");
            await scope.Locator("#uft-save").ClickAsync();

            await Expect(Page.Locator("#uft-said")).ToHaveTextAsync("Saved Aminoff Freight, Oslo.", new() { Timeout = 10_000 });
            await Expect(scope.Locator("[data-ui-form-tab-count]")).ToHaveCountAsync(0);
        });
    });

    [Fact]
    public Task On_a_phone_the_tab_row_stays_in_the_page_the_arrows_move_between_tabs_and_a_refused_save_shows_its_field() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(390, 844);
        await OpenUiPageAsync("form-tabs", "Form tabs");
        var scope = Page.Locator("[data-testid='ui-form-tabs']");
        var address = scope.GetByRole(AriaRole.Tab, new() { Name = "Address" });
        await scope.ScrollIntoViewIfNeededAsync();

        await StepAsync("the tab row scrolls inside its box, never the page, and the arrows move between tabs", async () =>
        {
            var widths = await Page.EvaluateAsync<double[]>("() => [document.documentElement.scrollWidth, document.documentElement.clientWidth]");
            await scope.GetByRole(AriaRole.Tab, new() { Name = "Details" }).FocusAsync();

            await Page.Keyboard.PressAsync("ArrowRight");

            await Expect(address).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(scope.Locator("#uft-street")).ToBeVisibleAsync();
            Assert.True(widths[0] <= widths[1], $"the page is wider than a phone: {widths[0]} > {widths[1]}");
        });

        await StepAsync("a refused save opens the tab and focuses its first invalid field on screen", async () =>
        {
            // The email is on the first tab, which the arrow just left.
            await scope.GetByRole(AriaRole.Tab, new() { Name = "Details" }).ClickAsync();
            await scope.Locator("#uft-email").FillAsync("ops@aminoff.example");
            await scope.GetByRole(AriaRole.Tab, new() { Name = "Notes" }).ClickAsync();

            await scope.Locator("#uft-save").ClickAsync();

            await Expect(scope.Locator("#uft-street")).ToBeFocusedAsync(new() { Timeout = 10_000 });
            await Expect(address).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(scope.Locator("#uft-street")).ToBeInViewportAsync();
        });
    });
}
