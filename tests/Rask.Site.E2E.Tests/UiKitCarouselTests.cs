using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     Flux's carousel on the running site, under a real pointer and real keys: one journey over one load of the page.
/// </summary>
/// <remarks>
///     What a unit test cannot see: that the track scrolls and snaps, and that the runtime's carousel hook keeps
///     the arrows, the slides' marks and the indicators in step with it — with nothing sent to the page.
/// </remarks>
public sealed class UiKitCarouselTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // Resolves once the track has stood, for six frames, where the given slide starts.
    private const string RestsOn =
        "(carousel, place) => new Promise(resolve => { const track = carousel.querySelector('[data-ui-carousel-track]'); "
        + "const slide = carousel.querySelectorAll('[data-ui-carousel-slide]')[place - 1]; const started = performance.now(); let still = 0; "
        + "const look = () => { const off = Math.abs(slide.getBoundingClientRect().left - track.getBoundingClientRect().left); "
        + "still = off < 1 ? still + 1 : 0; if (still >= 6) return resolve('at rest on slide ' + place); "
        + "if (performance.now() - started > 8000) return resolve('never: ' + Math.round(off) + 'px from slide ' + place); "
        + "requestAnimationFrame(look); }; look(); })";

    // Resolves, once the track has stood still for six frames, with the place of the slide marked selected.
    private const string StandsOn =
        "carousel => new Promise(resolve => { const track = carousel.querySelector('[data-ui-carousel-track]'); "
        + "let last = NaN, still = 0; const look = () => { still = Math.abs(track.scrollLeft - last) < 1 ? still + 1 : 0; last = track.scrollLeft; "
        + "if (still >= 6) return resolve([...carousel.querySelectorAll('[data-ui-carousel-slide]')].findIndex(s => s.hasAttribute('data-selected')) + 1); "
        + "requestAnimationFrame(look); }; look(); })";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_carousel_moves_by_its_arrows_indicators_named_controls_and_autoplay_and_keeps_its_marks_in_step() => RunAsync(async () =>
    {
        await OpenUiPageAsync("carousel", "Carousel");

        // First, while the page is fresh: autoplay moves on from the moment the page is up, so a step that came later
        // would find it on some other slide.
        await StepAsync("autoplay moves on by itself and holds under the pointer", async () =>
        {
            var carousel = await ExampleAsync("autoplay");
            await Page.Mouse.MoveAsync(2, 2);

            await Expect(Slide(carousel, 2)).ToHaveAttributeAsync("data-selected", "", new LocatorAssertionsToHaveAttributeOptions { Timeout = 8_000 });

            await carousel.Locator("[data-ui-carousel-track]").HoverAsync();
            // The hold starts where the hover lands, not on the slide seen a moment before: a busy runner can let the
            // interval move it once more first. The mouseover stopped the timer; a move already begun still finishes.
            var held = await carousel.EvaluateAsync<int>(StandsOn);
            await Page.WaitForTimeoutAsync(4_500);
            await Expect(Slide(carousel, held)).ToHaveAttributeAsync("data-selected", "");
            var slides = await carousel.Locator("[data-ui-carousel-slide]").CountAsync();
            await Page.Mouse.MoveAsync(2, 2);
            await Expect(Slide(carousel, held % slides + 1)).ToHaveAttributeAsync("data-selected", "", new LocatorAssertionsToHaveAttributeOptions { Timeout = 8_000 });
        });

        await StepAsync("every example on the page renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-carousel-basic|ui-carousel-indicators|ui-carousel-autoplay|ui-carousel-external|ui-carousel-position|ui-carousel-fade|ui-carousel-page|ui-carousel-outside|ui-carousel-rewind|ui-carousel-disabled"));

        await StepAsync("the arrows move a slide at a time and each leaves at the end it points to", async () =>
        {
            var carousel = await ExampleAsync("basic");
            var previous = carousel.Locator("[data-direction='previous']");
            var next = carousel.Locator("[data-direction='next']");
            await Expect(Slide(carousel, 1)).ToHaveAttributeAsync("data-selected", "");
            await Expect(previous).ToHaveCSSAsync("opacity", "0");
            await Expect(previous.Locator("button")).ToBeDisabledAsync();

            await next.Locator("button").ClickAsync();

            await Expect(Slide(carousel, 2)).ToHaveAttributeAsync("data-selected", "");
            await Expect(Slide(carousel, 1)).Not.ToHaveAttributeAsync("data-selected", "");
            await Expect(previous).ToHaveCSSAsync("opacity", "1");
            await Expect(previous.Locator("button")).ToBeEnabledAsync();
            await next.Locator("button").ClickAsync();
            await Expect(Slide(carousel, 3)).ToHaveAttributeAsync("data-selected", "");
            await Expect(carousel).ToHaveAttributeAsync("data-at-end", "");
            await Expect(next).ToHaveCSSAsync("opacity", "0");
            await Expect(next.Locator("button")).ToBeDisabledAsync();
            await previous.Locator("button").FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(Slide(carousel, 2)).ToHaveAttributeAsync("data-selected", "");
            // The slide really is in view: the track comes to rest where its second slide starts.
            Assert.Equal("at rest on slide 2", await carousel.EvaluateAsync<string>(RestsOn, 2));
        });

        await StepAsync("an indicator goes to its slide and follows a scroll made by hand", async () =>
        {
            var carousel = await ExampleAsync("indicators");
            var dots = carousel.Locator("[data-rask-carousel-indicators] button");
            await Expect(dots).ToHaveCountAsync(3);
            await Expect(dots.Nth(0)).ToHaveAttributeAsync("aria-current", "true");

            await dots.Nth(2).ClickAsync();

            await Expect(Slide(carousel, 3)).ToHaveAttributeAsync("data-selected", "");
            await Expect(dots.Nth(2)).ToHaveAttributeAsync("aria-current", "true");
            await Expect(dots.Nth(0)).Not.ToHaveAttributeAsync("aria-current", "true");
            await carousel.Locator("[data-ui-carousel-track]").EvaluateAsync("track => track.scrollTo({ left: 0, behavior: 'instant' })");
            await Expect(dots.Nth(0)).ToHaveAttributeAsync("aria-current", "true");
            await Expect(Slide(carousel, 1)).ToHaveAttributeAsync("data-selected", "");
        });

        await StepAsync("controls elsewhere on the page move the carousel that carries their name and dim at its ends", async () =>
        {
            var carousel = await ExampleAsync("external");
            var controls = Page.Locator("[data-testid='ui-carousel-external'] [data-ui-carousel-controls]");
            var previous = controls.Locator("[data-direction='previous']");
            var next = controls.Locator("[data-direction='next']");
            var track = carousel.Locator("[data-ui-carousel-track]");
            await Expect(previous).ToHaveCSSAsync("opacity", "0.5");
            await Expect(carousel.Locator("[data-direction]")).ToHaveCountAsync(0);

            await next.Locator("button").ClickAsync();

            await Expect(previous).ToHaveCSSAsync("opacity", "1");
            await Expect(previous.Locator("button")).ToBeEnabledAsync();
            Assert.True(await track.EvaluateAsync<double>("track => track.scrollLeft") > 0, "the named carousel did not move.");
            await previous.Locator("button").ClickAsync();
            await Expect(carousel).ToHaveAttributeAsync("data-at-start", "");
            await Expect(previous).ToHaveCSSAsync("opacity", "0.5");
        });

        await StepAsync("page advance moves by the slides in view, rewind goes back to the first and disabled moves nothing", async () =>
        {
            var paged = await ExampleAsync("page");
            var rewinding = Page.Locator("[data-testid='ui-carousel-rewind'] [data-ui-carousel]");
            var disabled = Page.Locator("[data-testid='ui-carousel-disabled'] [data-ui-carousel]");

            await paged.Locator("[data-direction='next'] button").ClickAsync();

            await Expect(Slide(paged, 1)).Not.ToHaveAttributeAsync("data-selected", "");
            await Expect(Slide(paged, 2)).Not.ToHaveAttributeAsync("data-selected", "");
            await rewinding.ScrollIntoViewIfNeededAsync();
            var onward = rewinding.Locator("[data-direction='next'] button");
            await onward.ClickAsync();
            await Expect(Slide(rewinding, 2)).ToHaveAttributeAsync("data-selected", "");
            await onward.ClickAsync();
            await Expect(Slide(rewinding, 3)).ToHaveAttributeAsync("data-selected", "");
            // At the end — once the track has come to rest there — the next arrow is still shown, and takes it back to
            // the first slide: a carousel that rewinds says no data-at-end.
            Assert.Equal("at rest on slide 3", await rewinding.EvaluateAsync<string>(RestsOn, 3));
            await Expect(rewinding).Not.ToHaveAttributeAsync("data-at-end", "");
            await Expect(rewinding.Locator("[data-direction='next']")).ToHaveCSSAsync("opacity", "1");
            await Expect(onward).ToBeEnabledAsync();
            await onward.ClickAsync();
            await Expect(Slide(rewinding, 1)).ToHaveAttributeAsync("data-selected", "");
            await disabled.ScrollIntoViewIfNeededAsync();
            await Expect(disabled.Locator("button:disabled")).ToHaveCountAsync(5);
        });
    });

    private static ILocator Slide(ILocator carousel, int place) => carousel.Locator("[data-ui-carousel-slide]").Nth(place - 1);

    private async Task<ILocator> ExampleAsync(string example)
    {
        var carousel = Page.Locator($"[data-testid='ui-carousel-{example}'] [data-ui-carousel]");
        await Expect(carousel).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
        await carousel.ScrollIntoViewIfNeededAsync();
        return carousel;
    }
}
