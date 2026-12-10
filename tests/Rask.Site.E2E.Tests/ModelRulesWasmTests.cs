using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     A form's own model with a rule across its fields (<c>IRules</c>), through the validation guide's example on the
///     WebAssembly host: a delivery on its pickup day is refused under Delivery with nothing written on the form, and the
///     form does not ship. At a desktop and a phone width.
/// </summary>
public sealed class ModelRulesWasmTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(390, 844)]
    public Task The_models_own_rule_refuses_a_delivery_on_its_pickup_day(int width, int height) => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(width, height);
        await Page.GotoAsync(Docs + "/guides/forms-validation");
        await WaitForInteractiveAsync();
        var demo = Page.Locator(".sample-result-body:has(#vmr-delivery)");
        await Expect(demo).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await demo.ScrollIntoViewIfNeededAsync();

        await demo.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Ship" }).ClickAsync();

        await Expect(demo.GetByText("Delivery must be after pickup.")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(demo.GetByText("Shipped:")).ToHaveCountAsync(0);
    });
}
