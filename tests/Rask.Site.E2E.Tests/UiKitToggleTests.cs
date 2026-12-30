using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     Flux's toggle on the running site, under a real pointer and real keys: one journey over one load of the page.
/// </summary>
/// <remarks>
///     What only a browser shows: that a press, Space and Enter turn it, that the stylesheet swaps the drawing on
///     <c>data-checked</c>, that its tooltip shows under the pointer, that a bound toggle that saves waits visibly, and
///     that a disabled one takes no press. What it renders — its role, its starting state, no handler when nobody
///     listens, the tooltip naming it, the disabled attribute — is <c>Rask.Old.Tests</c>' <c>UiToggleTests</c>.
/// </remarks>
public sealed class UiKitToggleTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // Notes, from before the press, whether the runtime ever marked the button waiting. A look taken AFTER the press
    // can miss the whole save: the first handler a WebAssembly page runs keeps the browser's one thread long enough
    // on a slow machine for the mark to come and go before the next look gets in.
    private const string Watch =
        "toggle => { window.__toggleWaited = false; new MutationObserver(() => { "
        + "if (toggle.hasAttribute('data-loading')) window.__toggleWaited = true; })"
        + ".observe(toggle, { attributes: true, attributeFilter: ['data-loading'] }); }";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_toggle_turns_by_press_and_keys_shows_its_tooltip_waits_visibly_while_it_saves_and_takes_no_press_when_disabled() => RunAsync(async () =>
    {
        await OpenUiPageAsync("toggle", "Toggle");
        var scope = Page.Locator("main");
        await Expect(scope).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
        await scope.ScrollIntoViewIfNeededAsync();
        var basic = scope.Locator("[data-testid='ui-toggle-basic'] [data-ui-toggle]");

        await StepAsync("a press, Space and Enter each turn it, the solid drawing shows only while it is on, and an arrow does nothing", async () =>
        {
            var solid = basic.Locator("svg[fill='currentColor']");
            var outline = basic.Locator("svg[stroke='currentColor']");
            await Expect(solid).ToBeHiddenAsync();

            await basic.ClickAsync();
            await Expect(basic).ToHaveAttributeAsync("aria-checked", "true");
            await Expect(solid).ToBeVisibleAsync();
            await Expect(outline).ToBeHiddenAsync();

            await basic.FocusAsync();
            await Page.Keyboard.PressAsync("Space");
            await Expect(basic).ToHaveAttributeAsync("aria-checked", "false");
            await Expect(outline).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(basic).ToHaveAttributeAsync("aria-checked", "true");

            // An arrow is not its key, and the keys leave the focus where it was.
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(basic).ToHaveAttributeAsync("aria-checked", "true");
            await Expect(basic).ToBeFocusedAsync();
        });

        await StepAsync("its tooltip shows under the pointer, over a toggle forty pixels wide", async () =>
        {
            var tip = scope.Locator("[data-testid='ui-toggle-basic'] [data-ui-tooltip-content]");
            // The pointer still rests where step 1 pressed, and a press keeps a tooltip away until the pointer comes
            // back: leave the toggle, with the pointer and the focus, then come back to it.
            await basic.BlurAsync();
            await Page.Mouse.MoveAsync(0, 0);
            await basic.HoverAsync();
            await Expect(tip).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Expect(tip).ToHaveTextAsync("Fast mode");
            Assert.Equal(40, (await basic.BoundingBoxAsync())!.Width, 0.5);
        });

        await StepAsync("a bound toggle that saves shows its spinner while it waits and the page hears the written value", async () =>
        {
            var toggle = scope.Locator("[data-testid='ui-toggle-saving'] [data-ui-toggle]");
            var says = scope.Locator("[data-testid='ui-toggle-saves']");
            await Expect(says).ToContainTextAsync("Saved as inactive · 0 saves");
            await toggle.EvaluateAsync(Watch);

            await toggle.ClickAsync();

            // The member is written before the page's handler runs, and the handler takes 600 ms: the runtime marks
            // the button after 200, and takes the mark off when the answer is in.
            await Expect(says).ToContainTextAsync("Saved as active · 1 saves", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
            Assert.True(await Page.EvaluateAsync<bool>("() => window.__toggleWaited"), "the toggle was never marked data-loading while it saved.");
            await Expect(toggle).Not.ToHaveAttributeAsync("data-loading", "");
            // What the mark draws, held still rather than caught in passing: the spinner in the icon's place, no pointer.
            await toggle.EvaluateAsync("toggle => toggle.setAttribute('data-loading', '')");
            await Expect(toggle.Locator("[data-ui-loading-indicator]")).ToHaveCSSAsync("opacity", "1");
            await Expect(toggle.Locator("svg[fill='currentColor']")).ToHaveCSSAsync("opacity", "0");
            await Expect(toggle).ToHaveCSSAsync("pointer-events", "none");
            await toggle.EvaluateAsync("toggle => toggle.removeAttribute('data-loading')");
            await Expect(toggle).ToHaveAttributeAsync("aria-checked", "true");
        });

        await StepAsync("a page that keeps the state hears each turn and stateful labels follow their own", async () =>
        {
            var sound = scope.Locator("[data-testid='ui-toggle-stateful-icon'] [data-ui-toggle]");
            var labelled = scope.Locator("[data-testid='ui-toggle-stateful-label'] [data-ui-toggle]");
            await Expect(scope.Locator("[data-testid='ui-toggle-sound']")).ToHaveTextAsync("Muted");
            await Expect(labelled.Locator("span:visible")).ToHaveTextAsync("Sound off");

            await sound.ClickAsync();
            await labelled.ClickAsync();

            await Expect(scope.Locator("[data-testid='ui-toggle-sound']")).ToHaveTextAsync("Playing");
            await Expect(sound).ToHaveAttributeAsync("aria-checked", "true");
            await Expect(labelled.Locator("span:visible")).ToHaveTextAsync("Sound on");
        });

        await StepAsync("a disabled toggle is dimmed and takes no press", async () =>
        {
            var disabled = scope.Locator("[data-testid='ui-toggle-disabled'] [data-ui-toggle]");
            await disabled.ScrollIntoViewIfNeededAsync();

            await disabled.ClickAsync(new LocatorClickOptions { Force = true });

            await Expect(disabled).ToHaveCSSAsync("opacity", "0.5");
            await Expect(disabled).ToHaveAttributeAsync("aria-checked", "false");
        });
    });
}
