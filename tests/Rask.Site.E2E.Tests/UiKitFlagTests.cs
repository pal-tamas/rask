using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     Flux's flag on the running site: the drawings are files the build copied into <c>wwwroot/flags</c>,
///     so what only a browser can show is that each one is really served and really drawn. One journey over one load
///     of the page.
/// </summary>
/// <remarks>
///     What it renders — the <c>/flags/</c> source, an empty <c>alt</c> by default, an app's own source and words in
///     place of the country's — is <c>Rask.Old.Tests</c>' <c>UiFlagTests</c>.
/// </remarks>
public sealed class UiKitFlagTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string Drawn = "img => img.complete && img.naturalWidth > 0";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task Every_flag_is_served_from_the_apps_own_files_drawn_at_its_size_and_follows_the_country_picked() => RunAsync(async () =>
    {
        await OpenUiPageAsync("flag", "Flag");
        var scope = Page.Locator("main");
        await Expect(scope).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
        await scope.ScrollIntoViewIfNeededAsync();

        await StepAsync("every example on the page renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-flag-basic|ui-flag-sizes|ui-flag-circle|ui-flag-country|ui-flag-currency|ui-flag-analytics|ui-flag-custom|ui-flag-accessibility"));

        await StepAsync("every flag of the first example is served from the app's own files and drawn three by two", async () =>
        {
            var flags = scope.Locator("[data-testid='ui-flag-basic'] [data-ui-flag]");

            await Expect(flags).ToHaveCountAsync(7);

            for (var at = 0; at < 7; at++)
            {
                var image = flags.Nth(at).Locator("img");
                await image.ScrollIntoViewIfNeededAsync();
                await Expect(image).ToHaveJSPropertyAsync("complete", true);
                Assert.True(await image.EvaluateAsync<bool>(Drawn), $"flag {at} was not drawn: its file was not served.");
                var box = (await flags.Nth(at).BoundingBoxAsync())!;
                Assert.Equal(24, box.Width, 0.5);
                Assert.Equal(16, box.Height, 0.5);
            }
        });

        await StepAsync("the five sizes are five widths and a circle is as tall as it is wide", async () =>
        {
            var sizes = scope.Locator("[data-testid='ui-flag-sizes'] [data-ui-flag]");
            var circle = scope.Locator("[data-testid='ui-flag-circle'] [data-ui-flag]").First;

            var widths = new List<double>();
            for (var at = 0; at < 5; at++)
            {
                widths.Add(Math.Round((await sizes.Nth(at).BoundingBoxAsync())!.Width, 1));
            }

            var round = (await circle.BoundingBoxAsync())!;

            Assert.Equal([48, 40, 32, 24, 20], widths);
            Assert.Equal(round.Width, round.Height, 0.5);
            Assert.True(await circle.Locator("img").EvaluateAsync<bool>(Drawn), "the circle's flag was not drawn.");
        });

        await StepAsync("a country picked in the select shows its flag in the button and reaches the page", async () =>
        {
            var example = scope.Locator("[data-testid='ui-flag-country']");
            var button = example.Locator("button[role='combobox']");
            await button.ScrollIntoViewIfNeededAsync();
            await Expect(button.Locator("[data-ui-flag]")).ToHaveAttributeAsync("data-country", "US");

            await button.ClickAsync();
            await example.Locator("[role='option']", new LocatorLocatorOptions { HasText = "Canada" }).ClickAsync();

            await Expect(scope.Locator("[data-testid='ui-flag-country-says']")).ToHaveTextAsync("Ships to CA.");
            await Expect(button.Locator("[data-ui-flag]")).ToHaveAttributeAsync("data-country", "CA");
            await Expect(button.Locator("[data-ui-flag] img")).ToHaveJSPropertyAsync("complete", true);
            Assert.True(await button.Locator("[data-ui-flag] img").EvaluateAsync<bool>(Drawn), "the picked country's flag was not drawn.");
        });

        await StepAsync("a flag on its own is given the country's name as its words", async () =>
        {
            var named = scope.Locator("[data-testid='ui-flag-accessibility'] [data-ui-flag] img");
            await named.Last.ScrollIntoViewIfNeededAsync();

            await Expect(named.Last).ToHaveAttributeAsync("alt", "Canada");
        });
    });
}
