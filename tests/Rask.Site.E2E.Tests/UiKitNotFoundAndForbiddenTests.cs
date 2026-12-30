using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The UI tab's page for the built-in 404 and 403: <c>Ui.NotFound</c>, a warning callout with the way home, and
///     <c>Ui.Forbidden</c>, a danger callout a page draws in place of what the reader may not see. One journey over one
///     load of the page.
/// </summary>
/// <remarks>
///     What only a browser shows: that the kit's sheet paints the callout's border, that its way home is the UI tab's,
///     and that a page deciding for itself swaps the forbidden callout for its content once the reader may see it. The
///     sentences and the alert role are <c>Rask.Old.Tests</c>' <c>UiNotFoundTests</c> and <c>UiForbiddenTests</c>.
/// </remarks>
public sealed class UiKitNotFoundAndForbiddenTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_not_found_callout_is_painted_and_a_page_that_decides_for_itself_shows_forbidden_until_the_reader_may_see_it() => RunAsync(async () =>
    {
        await OpenUiPageAsync("not-found", "Not found and forbidden");

        await StepAsync("the not-found callout leads back to the UI tab's home and is painted with a border by the kit's sheet", async () =>
        {
            var callout = Page.Locator("[data-testid='ui-not-found'] [data-ui-callout]");
            await callout.ScrollIntoViewIfNeededAsync();

            await Expect(callout.GetByRole(AriaRole.Link, new() { Name = "Back to home" })).ToHaveAttributeAsync("href", new Regex("/ui/?$"));
            var border = await callout.EvaluateAsync<string>("el => getComputedStyle(el).borderTopColor");

            Assert.NotEqual("rgba(0, 0, 0, 0)", border);
        });

        await StepAsync("turning the admin switch replaces the forbidden callout with the records", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-forbidden']");
            await scope.ScrollIntoViewIfNeededAsync();
            await Expect(scope.GetByRole(AriaRole.Alert)).ToHaveCountAsync(1);

            // The switch's input is sr-only under its track: a reader clicks the label, as the switch page's own test does.
            await scope.Locator("label[for='uf-admin']").ClickAsync();

            await Expect(scope.Locator("#uf-records")).ToHaveTextAsync("Three suppliers, 412 deliveries.", new() { Timeout = 10_000 });
            await Expect(scope.GetByRole(AriaRole.Alert)).ToHaveCountAsync(0);
        });
    });
}
