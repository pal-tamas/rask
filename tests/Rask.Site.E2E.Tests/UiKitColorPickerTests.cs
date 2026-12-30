using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     Flux's color picker, in a browser: what only one can show — the dialog opening by command and closing by
///     itself, where it hangs, focus, the pointer dragging the area and a slider, the sheet a phone gets, and
///     the clipboard. Two journeys, each over one load of the page: the first picker on the page, then its variants.
/// </summary>
/// <remarks>
///     What a picker renders — a disabled one's disabled controls among it — is <c>Rask.Old.Tests</c>'
///     <c>UiColorPickerTests</c>.
/// </remarks>
[Collection(ClipboardCollection.Name)]
public sealed class UiKitColorPickerTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    private ILocator Intro => Page.Locator("[data-testid='ui-color-picker']");

    private ILocator State => Page.Locator("[data-testid='ui-color-picker-state']");

    // Each example's result, by the name the page gives it.
    private ILocator Demo(string name) => Page.Locator($"[data-testid='ui-color-picker-{name}']");

    [Fact]
    public Task The_picker_opens_under_its_trigger_follows_keys_text_and_the_pointer_and_is_a_sheet_on_a_phone() => RunAsync(async () =>
    {
        await OpenAsync();
        var opener = Intro.Locator("[data-ui-color-picker-swatch-button]");
        var dialog = Intro.Locator("dialog");
        var thumb = Intro.Locator("[data-ui-color-picker-area-thumb]");
        var input = Intro.Locator("[data-ui-color-picker-input]");

        await StepAsync("the swatch button opens a modal popover under the trigger and focuses the area", async () =>
        {
            await opener.ClickAsync();

            await Expect(dialog).ToBeVisibleAsync();
            await Expect(opener).ToHaveAttributeAsync("aria-expanded", "true");
            var trigger = await Intro.Locator("[data-ui-color-picker-trigger]").BoundingBoxAsync();
            var popover = await dialog.BoundingBoxAsync();
            // Flux's gap is five pixels; the popover lines up with the trigger's start and is 260px wide.
            Assert.Equal(trigger!.X, popover!.X, 1);
            Assert.Equal(trigger.Y + trigger.Height + 5, popover.Y, 1);
            Assert.Equal(260, popover.Width, 1);
            Assert.True(await dialog.EvaluateAsync<bool>("d => d.matches(':modal')"));
            await Expect(thumb).ToBeFocusedAsync();
        });

        await StepAsync("the area's keys change the colour live and the page hears it", async () =>
        {
            await Page.Keyboard.PressAsync("ArrowRight");

            // 61% saturation to 63%: #bada55 to #b9da51, as on Flux.
            await Expect(input).ToHaveValueAsync("#b9da51");
            await Expect(Intro.Locator("[data-ui-color-picker-popover-input]")).ToHaveValueAsync("#b9da51");
            await Expect(State).ToContainTextAsync("Theme: #b9da51.");
        });

        await StepAsync("Escape and a click outside close the popover and focus returns to the button", async () =>
        {
            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(opener).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(opener).ToBeFocusedAsync();

            await opener.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            await Page.Mouse.ClickAsync(5, 300);

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(opener).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("ArrowDown in the input opens the popover and Escape returns to the input", async () =>
        {
            await input.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "true");

            await Page.Keyboard.PressAsync("Escape");

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(input).ToBeFocusedAsync();
            await Expect(input).ToHaveAttributeAsync("aria-expanded", "false");
        });

        await StepAsync("a typed colour is normalised on Enter and the input is left", async () =>
        {
            await input.FillAsync("rebeccapurple");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(input).ToHaveValueAsync("#663399");
            await Expect(State).ToContainTextAsync("Theme: #663399.");
            await Expect(input).Not.ToBeFocusedAsync();
        });

        await StepAsync("a wide-gamut colour becomes what Flux's picker makes of it", async () =>
        {
            await input.FillAsync("oklch(0.7 0.1 200)");
            await Page.Keyboard.PressAsync("Enter");

            // Lightness, chroma and hue read as red, green and blue: Flux's own answer, kept.
            await Expect(input).ToHaveValueAsync("#0100c8");
            await Expect(State).ToContainTextAsync("Theme: #0100c8.");
        });

        await StepAsync("text that is no colour is put back when the input is left", async () =>
        {
            await ResetIntroAsync();

            await input.FillAsync("not a colour");
            await Page.Keyboard.PressAsync("Tab");

            await Expect(input).ToHaveValueAsync("#bada55");
            await Expect(State).ToContainTextAsync("Theme: #bada55.");
        });

        await StepAsync("dragging the area follows the pointer and stops at its edge", async () =>
        {
            await opener.ClickAsync();
            var area = await Intro.Locator("[data-ui-color-picker-area]").BoundingBoxAsync();
            await Page.Mouse.MoveAsync(area!.X + (area.Width / 2), area.Y + (area.Height / 2));
            await Page.Mouse.DownAsync();
            await Expect(thumb).ToHaveAttributeAsync("aria-valuetext", "Saturation 50%, brightness 50%");
            // Out past the top right corner: the area keeps the pointer, and the thumb stops in the corner.
            await Page.Mouse.MoveAsync(area.X + area.Width + 80, area.Y - 60, new MouseMoveOptions { Steps = 6 });
            await Expect(thumb).ToHaveAttributeAsync("aria-valuetext", "Saturation 100%, brightness 100%");
            await Page.Mouse.UpAsync();

            // Hue 74 at full saturation and brightness.
            await Expect(input).ToHaveValueAsync("#c2ff00");
        });

        await StepAsync("a press on the hue track moves the hue and the arrows step it", async () =>
        {
            await ResetIntroAsync();
            var hue = Intro.Locator("[data-channel='hue'] input[type='range']");

            await opener.ClickAsync();
            var track = await Intro.Locator("[data-channel='hue']").BoundingBoxAsync();
            await Page.Mouse.ClickAsync(track!.X + (track.Width / 2), track.Y + (track.Height / 2));
            await Expect(hue).ToHaveValueAsync("180");
            await Expect(hue).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(hue).ToHaveValueAsync("181");
            await Page.Keyboard.PressAsync("Shift+ArrowRight");

            await Expect(hue).ToHaveValueAsync("191");
            await Expect(input).ToHaveValueAsync("#55c2da");
        });

        await StepAsync("the page keys on the area and the arrows on a swatch do not scroll the page", async () =>
        {
            await ResetIntroAsync();

            await opener.ClickAsync();
            await Expect(thumb).ToBeFocusedAsync();
            var before = await Page.EvaluateAsync<double>("scrollY");
            await Page.Keyboard.PressAsync("PageDown");
            await Page.Keyboard.PressAsync("ArrowDown");
            await Intro.Locator("[data-ui-color-picker-swatch]").First.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowDown");

            await Expect(Intro.Locator("[data-ui-color-picker-swatch]").Nth(8)).ToBeFocusedAsync();
            Assert.Equal(before, await Page.EvaluateAsync<double>("scrollY"));
        });

        // The popover is still open from the step before.
        await StepAsync("a press on the area leaves focus where it was", async () =>
        {
            var popoverInput = Intro.Locator("[data-ui-color-picker-popover-input]");
            await popoverInput.FocusAsync();
            var area = await Intro.Locator("[data-ui-color-picker-area]").BoundingBoxAsync();

            await Page.Mouse.ClickAsync(area!.X + (area.Width / 4), area.Y + (area.Height / 4));

            await Expect(thumb).ToHaveAttributeAsync("aria-valuetext", "Saturation 25%, brightness 75%");
            await Expect(popoverInput).ToBeFocusedAsync();
        });

        await StepAsync("on a phone the popover is a sheet that holds the colour until Select", async () =>
        {
            await ResetIntroAsync();
            // Reached at a desktop's width, where the sidebar is on the page, then narrowed: the picker learns the
            // width when its popover opens. The steps after this one stay on the phone's width.
            await Page.SetViewportSizeAsync(390, 844);
            await Intro.ScrollIntoViewIfNeededAsync();
            var popoverInput = Intro.Locator("[data-ui-color-picker-popover-input]");

            await opener.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            var sheet = (await dialog.BoundingBoxAsync())!;
            // Flux's sheet at 390: 336 wide, centred both ways, over a page that does not scroll.
            Assert.Equal(336, sheet.Width, 1);
            Assert.Equal((390 - sheet.Width) / 2, sheet.X, 1);
            Assert.Equal((844 - sheet.Height) / 2, sheet.Y, 1);
            Assert.Equal("hidden", await Page.EvaluateAsync<string>("getComputedStyle(document.documentElement).overflowY"));
            await Expect(Intro.Locator("[data-ui-color-picker-sheet]")).ToHaveCSSAsync("width", "2px");
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(popoverInput).ToHaveValueAsync("#b9da51");
            await Expect(input).ToHaveValueAsync("#bada55");
            await Expect(State).ToContainTextAsync("Theme: #bada55.");
            await dialog.GetByText("Cancel").ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(input).ToHaveValueAsync("#bada55");
            await opener.ClickAsync();
            await Expect(popoverInput).ToHaveValueAsync("#bada55");
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(popoverInput).ToHaveValueAsync("#b9da51");
            await dialog.GetByText("Select").ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(input).ToHaveValueAsync("#b9da51");
            await Expect(State).ToContainTextAsync("Theme: #b9da51.");
        });

        await StepAsync("on a phone a swatch is taken at once and closes the sheet", async () =>
        {
            await opener.ClickAsync();
            await Expect(Intro.Locator("[data-ui-color-picker-sheet]")).ToHaveCSSAsync("width", "2px");
            await Intro.Locator("[data-ui-color-picker-swatch]").Nth(3).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(input).ToHaveValueAsync("#eab308");
            await Expect(State).ToContainTextAsync("Theme: #eab308.");
        });
    });

    [Fact]
    public Task The_pickers_variants_take_swatches_alpha_a_button_parts_clear_copy_a_dropper_and_a_form() => RunAsync(async () =>
    {
        await OpenAsync();

        await StepAsync("a swatch sets the colour and the arrows walk the palette", async () =>
        {
            var swatches = Demo("swatches").Locator("[data-ui-color-picker]").Last;
            var palette = swatches.Locator("[data-ui-color-picker-swatch]");
            var input = swatches.Locator("[data-ui-color-picker-input]");

            // The second of Flux's two palettes: three colours, each with a label.
            await swatches.Locator("[data-ui-color-picker-swatch-button]").ClickAsync();
            await Expect(palette).ToHaveCountAsync(3);
            await palette.Nth(2).ClickAsync();
            await Expect(input).ToHaveValueAsync("#3b82f6");
            await Expect(palette.Nth(2)).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(swatches.Locator("[data-ui-color-picker-announce]")).ToHaveTextAsync("Blue selected");
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Expect(palette.Nth(1)).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("Enter");

            await Expect(input).ToHaveValueAsync("#22c55e");
            await Expect(swatches.Locator("dialog")).ToBeVisibleAsync();
            await CloseAsync(swatches);
        });

        await StepAsync("the alpha slider writes the opacity into the value", async () =>
        {
            // The fourth of the six formats: rgba, which has an alpha slider.
            var format = Demo("format").Locator("[data-ui-color-picker]").Nth(3);

            await format.Locator("[data-ui-color-picker-swatch-button]").ClickAsync();
            await format.Locator("[data-channel='alpha'] input[type='range']").FocusAsync();
            await Page.Keyboard.PressAsync("ArrowRight");

            await Expect(format.Locator("[data-ui-color-picker-input]")).ToHaveValueAsync("rgb(99 102 241 / 0.51)");
            await CloseAsync(format);
        });

        await StepAsync("the button trigger opens on a click and shows the picked colour", async () =>
        {
            var button = Demo("button");

            await button.Locator("[data-ui-color-picker-button]").ClickAsync();
            await Expect(button.Locator("dialog")).ToBeVisibleAsync();
            await button.Locator("[data-ui-color-picker-swatch]").First.ClickAsync();
            await Page.Keyboard.PressAsync("Escape");

            await Expect(button.Locator("[data-ui-color-picker-value]")).ToHaveTextAsync("#ef4444");
            await Expect(button.Locator("[data-ui-color-picker-button]")).ToBeFocusedAsync();
        });

        await StepAsync("the composed popover draws only the parts it was given", async () =>
        {
            var layout = Demo("layout");

            await layout.Locator("[data-ui-color-picker-swatch-button]").ClickAsync();
            await Expect(layout.Locator("dialog")).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("ArrowLeft");

            await Expect(layout.Locator("[data-ui-color-picker-popover-input]")).ToBeVisibleAsync();
            await Expect(layout.Locator("[data-ui-color-picker-swatches]")).ToHaveCountAsync(0);
            await Expect(layout.Locator("[data-ui-color-picker-input]")).Not.ToHaveValueAsync("#facade");
            await CloseAsync(layout);
        });

        await StepAsync("Clear empties the colour and a disabled picker does not open", async () =>
        {
            var clearable = Demo("clearable");
            var disabled = Demo("disabled");

            await clearable.Locator("[aria-label='Clear color']").ClickAsync();
            await Expect(Page.Locator("[data-testid='ui-color-picker-cleared']")).ToHaveTextAsync("Color: none.");
            await Expect(clearable.Locator("[data-ui-color-picker-input]")).ToHaveValueAsync("");
            await disabled.Locator("[data-ui-color-picker-swatch-button]").ClickAsync(new LocatorClickOptions { Force = true });

            await Expect(disabled.Locator("dialog")).ToBeHiddenAsync();
        });

        await StepAsync("the copy button puts the colour as it is written on the clipboard", async () =>
        {
            var copy = Demo("copyable").Locator("[data-ui-color-picker-copy]");

            await copy.ClickAsync();

            await Expect(copy).ToHaveAttributeAsync("data-copied", "");
            Assert.Equal("#0ff1ce", await Page.EvaluateAsync<string>("navigator.clipboard.readText()"));
        });

        await StepAsync("the dropper is there only where the browser has one", async () =>
        {
            var dropper = Demo("dropper");

            await dropper.Locator("[data-ui-color-picker-swatch-button]").ClickAsync();
            await Expect(dropper.Locator("dialog")).ToBeVisibleAsync();
            var has = await Page.EvaluateAsync<bool>("'EyeDropper' in window");

            await Expect(dropper.Locator("[data-ui-color-picker-dropper]")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Visible = has });
            await CloseAsync(dropper);
        });

        await StepAsync("in a form the colour is saved with the form and text that is no colour holds the save", async () =>
        {
            var form = Page.Locator("[data-testid='ui-color-picker-form']");
            var input = form.Locator("[data-ui-color-picker-input]");
            var saved = Page.Locator("[data-testid='ui-color-picker-saved']");
            await form.ScrollIntoViewIfNeededAsync();

            await input.FillAsync("#12");
            await form.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" }).ClickAsync();
            await Expect(form.Locator("#ui-color-picker-accent-error")).ToHaveTextAsync("Enter a valid color.");
            await Expect(input).ToHaveValueAsync("#12");
            await Expect(saved).ToContainTextAsync("nothing yet");
            await input.FillAsync("#123");
            await form.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" }).ClickAsync();

            await Expect(saved).ToContainTextAsync("Saved: #112233.");
            await Expect(input).ToHaveValueAsync("#112233");
            await Expect(form.Locator("#ui-color-picker-accent-error")).ToHaveTextAsync("");
        });
    });

    private async Task OpenAsync()
    {
        await OpenUiPageAsync("color-picker", "Color picker");
        await Intro.ScrollIntoViewIfNeededAsync();
    }

    // Closes a picker's popover, which is modal: while it is open nothing else on the page takes a press.
    private async Task CloseAsync(ILocator picker)
    {
        await Page.Keyboard.PressAsync("Escape");
        await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
    }

    // Puts the first picker back on its first colour by typing it, as a reader would, so a step's numbers — Flux's,
    // taken from #bada55 and the hue it carries — do not depend on what the steps before it did to the colour.
    private async Task ResetIntroAsync()
    {
        var dialog = Intro.Locator("dialog");
        if (await dialog.IsVisibleAsync())
        {
            await CloseAsync(Intro);
        }

        var input = Intro.Locator("[data-ui-color-picker-input]");
        await input.FillAsync("#bada55");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(input).ToHaveValueAsync("#bada55");
        await Expect(State).ToContainTextAsync("Theme: #bada55.");
    }
}
