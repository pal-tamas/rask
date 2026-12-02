using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The command palette and the button page, in a browser (<see cref="UiKitActionsJourneys" />).</summary>
public sealed class UiKitPaletteAndButtonTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitActionsJourneys(app, pw)
{
    [Fact]
    public Task The_command_palette_opens_by_its_shortcut_and_narrows_lights_and_runs_a_command_in_the_browser() => RunAsync(async () =>
    {
        await OpenUiPageAsync("command", "Command palette");

        await StepAsync("every command palette example renders with a real size", () => RealSize.EveryExampleAsync(Page, "ui-command|ui-command-modal"));

        await StepAsync("the shortcut opens the palette as a modal and Enter runs the narrowed command", async () =>
        {
            var dialog = Page.Locator("#search");
            await Expect(Page.Locator("[data-testid='ui-command-modal'] [data-rask-shortcut]")).ToBeVisibleAsync(
                new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            // The hook is installed when the runtime loads, so press until it is there to answer.
            for (var attempt = 0; attempt < 10 && !await dialog.IsVisibleAsync(); attempt++)
            {
                await Page.Keyboard.PressAsync("ControlOrMeta+k");
                await Page.WaitForTimeoutAsync(300);
            }

            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            // As Flux's: the modal opens with focus on nothing in it, and Tab takes it into the box.
            await Page.Keyboard.PressAsync("Tab");
            var box = dialog.Locator("[data-ui-command-input] input");
            await Expect(box).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });

            await box.PressSequentiallyAsync("chang");
            var shown = dialog.Locator("[data-ui-command-item]:not([data-hidden])");
            await Expect(shown).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(box).ToHaveAttributeAsync("aria-activedescendant", (await shown.GetAttributeAsync("id"))!);

            await Page.Keyboard.PressAsync("Enter");

            // The command runs and the box starts over; the palette stays open, as Flux's does, and Escape closes it.
            await Expect(Page.Locator("[data-testid='ui-command-modal']")).ToContainTextAsync("opened the changelog",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(box).ToHaveValueAsync("");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("the palette on the page narrows, lights and runs a command in the browser", async () =>
        {
            var palette = Page.Locator("[data-testid='ui-command'] [data-ui-command]");
            var box = palette.Locator("input");
            await box.ScrollIntoViewIfNeededAsync();
            await box.ClickAsync();

            async Task<string> LitAsync() =>
                await box.EvaluateAsync<string>(
                    "b => { const r = document.getElementById(b.getAttribute('aria-activedescendant') || ''); "
                    + "return r && r.hasAttribute('data-active') ? r.textContent.trim() : ''; }");

            // Focus lights the first command, and the arrows stop at the ends.
            await WaitForCursorAsync(LitAsync, "Assign to…");
            await Page.Keyboard.PressAsync("ArrowUp");
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(LitAsync, "Create new file");

            await box.PressSequentiallyAsync("zz");
            await Expect(palette.GetByText("No results found")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Expect(palette.Locator("[data-ui-command-item]:not([data-hidden])")).ToHaveCountAsync(0);

            await box.FillAsync("");
            await box.PressSequentiallyAsync("set");
            await palette.Locator("[data-ui-command-item]:not([data-hidden])").ClickAsync();
            await Expect(Page.Locator("[data-testid='ui-command']")).ToContainTextAsync("opened the settings",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(box).ToHaveValueAsync("");
        });
    });

    [Fact]
    public Task The_button_page_draws_every_button_as_Flux_does_shows_its_tooltip_waits_on_its_handler_and_navigates_inside_the_app() => RunAsync(async () =>
    {
        await OpenUiPageAsync("button", "Button");

        await StepAsync("the button page shows every Flux example drawn as Flux draws it", async () =>
        {
            var variants = Page.Locator("[data-testid='ui-button-variants'] [data-ui-button]");
            var outline = variants.Nth(0);

            // Flux's base size and its default: 40px tall, 16px either side, an 8px radius, a hairline border.
            await Expect(variants).ToHaveCountAsync(6);
            await Expect(outline).ToHaveCSSAsync("height", "40px");
            await Expect(outline).ToHaveCSSAsync("padding-left", "16px");
            await Expect(outline).ToHaveCSSAsync("border-top-left-radius", "8px");
            await Expect(outline).ToHaveCSSAsync("border-top-width", "1px");
            await Expect(Page.Locator("[data-testid='ui-button-outline-colors'] [data-ui-button]")).ToHaveCountAsync(17);
            await Expect(Page.Locator("[data-testid='ui-button-colors'] [data-ui-button]")).ToHaveCountAsync(10);
            await Expect(Page.Locator("[data-testid='ui-button-sizes'] [data-ui-button]").Nth(2)).ToHaveCSSAsync("height", "24px");
            await Expect(Page.Locator("[data-testid='ui-button-full-width'] [data-ui-button]")).ToBeVisibleAsync();
            await Expect(Page.Locator("[data-testid='ui-button-inset'] [data-ui-button]")).ToHaveCSSAsync("margin-top", "-6px");
        });

        await StepAsync("an icon pads its own side less and a button with only an icon is a square", async () =>
        {
            var icons = Page.Locator("[data-testid='ui-button-icons']");
            var export = icons.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Export" });
            var more = icons.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "More" });

            await Expect(export).ToHaveCSSAsync("padding-left", "12px");
            await Expect(export).ToHaveCSSAsync("padding-right", "16px");
            await Expect(export.Locator("svg")).ToHaveCSSAsync("width", "16px");
            await Expect(more).ToHaveCSSAsync("width", "40px");
            await Expect(more.Locator("svg")).ToHaveCSSAsync("width", "20px");
        });

        await StepAsync("grouped buttons share one border and keep their corners only at the ends", async () =>
        {
            var group = Page.Locator("[data-testid='ui-button-groups'] [data-ui-button-group]").First;
            var first = group.Locator("[data-ui-button]").Nth(0);
            var middle = group.Locator("[data-ui-button]").Nth(1);
            var last = group.Locator("[data-ui-button]").Nth(2);

            await Expect(first).ToHaveCSSAsync("border-top-left-radius", "8px");
            await Expect(first).ToHaveCSSAsync("border-top-right-radius", "0px");
            await Expect(middle).ToHaveCSSAsync("border-left-width", "0px");
            await Expect(middle).ToHaveCSSAsync("border-top-left-radius", "0px");
            await Expect(last).ToHaveCSSAsync("border-top-right-radius", "8px");
        });

        await StepAsync("buttons inside tooltips inside a group still fuse into one control", async () =>
        {
            var group = Page.Locator("[data-testid='ui-button-groups'] [data-ui-button-group]").Nth(1);
            var first = group.Locator("[data-ui-button]").Nth(0);
            var middle = group.Locator("[data-ui-button]").Nth(1);
            var last = group.Locator("[data-ui-button]").Nth(2);

            // Measured on Flux: the group reaches each button through its tooltip, by where the tooltip stands.
            await Expect(group.Locator("> [data-ui-tooltip]")).ToHaveCountAsync(3);
            await Expect(first).ToHaveCSSAsync("border-top-left-radius", "8px");
            await Expect(first).ToHaveCSSAsync("border-top-right-radius", "0px");
            await Expect(first).ToHaveCSSAsync("border-left-width", "1px");
            await Expect(middle).ToHaveCSSAsync("border-left-width", "0px");
            await Expect(middle).ToHaveCSSAsync("border-top-left-radius", "0px");
            await Expect(middle).ToHaveCSSAsync("border-top-right-radius", "0px");
            await Expect(last).ToHaveCSSAsync("border-left-width", "0px");
            await Expect(last).ToHaveCSSAsync("border-top-left-radius", "0px");
            await Expect(last).ToHaveCSSAsync("border-top-right-radius", "8px");
            await Expect(middle).ToHaveAccessibleNameAsync("Justify");
        });

        await StepAsync("an icon-only button still has a name", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-button-icons']");

            // A square holds one glyph, so its label cannot be visible text. Reaching it by accessible name
            // is the proof it is still announced rather than read out as "button" — "Add" by its tooltip.
            await Expect(scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }))
                .ToBeVisibleAsync();
            await Expect(scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add" }))
                .ToBeVisibleAsync();
        });

        await StepAsync("a button with a tooltip shows it while it is hovered and it goes on Escape", async () =>
        {
            var add = Page.Locator("[data-testid='ui-button-icons']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add" });
            var tip = add.Locator("xpath=..").Locator("> [data-ui-tooltip-content]");
            await add.EvaluateAsync("el => el.scrollIntoView({ block: 'center' })");

            // Named by the tooltip, shortcut and all, as the browser computes the name.
            await Expect(add).ToHaveAccessibleNameAsync("Add N");
            await Expect(tip).ToBeHiddenAsync();
            await add.HoverAsync();

            await Expect(tip).ToBeVisibleAsync();
            Assert.True(await tip.EvaluateAsync<bool>("el => el.matches(':popover-open')"), "the tooltip is not in the top layer");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(tip).ToBeHiddenAsync();
        });

        await StepAsync("a button waiting on its handler shows a spinner, keeps its width and takes one press", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-button-loading']");
            var save = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" });
            var count = scope.GetByText(new System.Text.RegularExpressions.Regex("^Saved "));
            await Expect(count).ToContainTextAsync("Saved 0 times", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });

            var before = await save.BoundingBoxAsync();

            // The WASM host ends the mark when the dispatch promise resolves, so it is up for the 1.5 s the handler
            // takes — and the button draws it as Flux does: the label fades out where it stands, so the width
            // holds, and the spinner fades in over it. What is drawn is read IN the page, from the moment the mark
            // goes on, and the second press goes in as soon as it is seen: a round trip per check took longer than
            // the 1.5 s on a slow runner, the handler was done by the second press, and that press was rightly a
            // second save.
            await save.EvaluateAsync("""
                el => {
                    const label = el.querySelector('span'), spinner = el.querySelector('[data-ui-loading-indicator]');
                    const read = () => ({
                        busy: el.getAttribute('aria-busy') === 'true',
                        label: getComputedStyle(label).opacity,
                        spinner: getComputedStyle(spinner).opacity,
                        pointerEvents: getComputedStyle(el).pointerEvents,
                        width: el.getBoundingClientRect().width,
                    });
                    let seen = false;
                    window.__raskDrawnWaiting = new Promise(done => {
                        const look = () => {
                            const now = read();
                            seen ||= now.busy;
                            if (seen && (!now.busy || (now.label === '0' && now.spinner === '1'))) done(now); else requestAnimationFrame(look);
                        };
                        look();
                    });
                }
                """);
            await save.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");

            await Expect(save).ToHaveAttributeAsync("aria-busy", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 5_000 });
            await Page.Keyboard.PressAsync("Enter");

            var drawn = await Page.EvaluateAsync<System.Text.Json.JsonElement>("() => window.__raskDrawnWaiting");
            Assert.True(drawn.GetProperty("busy").GetBoolean(), "the handler was done before the button was drawn as waiting.");
            Assert.Equal("0", drawn.GetProperty("label").GetString());
            Assert.Equal("1", drawn.GetProperty("spinner").GetString());
            Assert.Equal("none", drawn.GetProperty("pointerEvents").GetString());
            Assert.Equal(before!.Width, drawn.GetProperty("width").GetDouble(), 0.5);

            await Expect(count).ToContainTextAsync("Saved 1 time", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(save).Not.ToHaveAttributeAsync("aria-busy", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 5_000 });
            await Page.WaitForTimeoutAsync(2_000);
            await Expect(count).ToContainTextAsync("Saved 1 time ");
        });

        // Last: it leaves the page.
        await StepAsync("a button given a route navigates without reloading the app", async () =>
        {
            var button = Page.Locator("[data-testid='ui-button-route']")
                .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "See the badge" });

            // A value on window survives only a client-side navigation: a full document load starts a fresh window and
            // boots the app again, which is what a link without data-rask-nav costs even when its URL is the same.
            await Page.EvaluateAsync("() => { window.__raskStayedInApp = true; }");
            await button.ClickAsync();

            await Expect(Page.Locator("main h1")).ToContainTextAsync("Badge",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            Assert.True(await Page.EvaluateAsync<bool>("() => window.__raskStayedInApp === true"),
                "the button reloaded the app instead of navigating inside it.");
        });
    });
}
