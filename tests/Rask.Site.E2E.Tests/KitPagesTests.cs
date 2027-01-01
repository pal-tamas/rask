using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The UI tab on the published site: finding a component, reading its page, running an example of it, going back and
///     forward, in light and in dark, and the same on a phone, where the menu is a sheet.
/// </summary>
public sealed partial class KitPagesTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string Components = UiTab + "/components";

    private const string Sideways = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    private ILocator Heading => Page.Locator("main h1");

    private ILocator Menu => Page.Locator("aside[aria-label='Components']");

    [Fact]
    public Task A_reader_finds_a_component_runs_its_example_and_goes_back_and_forward() => RunAsync(async () =>
    {
        await OpenKitPageAsync("button", "Button");

        await StepAsync("the search leaves the pages that match, and emptied it has them all again", async () =>
        {
            var search = Menu.GetByLabel("Search components");
            var all = await Menu.GetByRole(AriaRole.Link).CountAsync();

            await search.FillAsync("otp");
            await Expect(Menu.GetByRole(AriaRole.Link)).ToHaveTextAsync(["Input OTP"]);
            await search.FillAsync("loading indicator");
            await Expect(Menu.GetByRole(AriaRole.Link).Filter(new() { HasText = "Spinner" })).ToHaveCountAsync(1);
            await search.FillAsync("spreadsheet");
            await Expect(Menu.GetByRole(AriaRole.Status)).ToHaveTextAsync("No component matches.");
            await search.FillAsync("");

            await Expect(Menu.GetByRole(AriaRole.Link)).ToHaveCountAsync(all);
        });

        await StepAsync("a page of the menu opens in place and is lit in it", async () =>
        {
            await Menu.GetByRole(AriaRole.Link, new() { Name = "Dialog", Exact = true }).ClickAsync();

            await Expect(Heading).ToHaveTextAsync("Dialog");
            await Expect(Menu.Locator("a[aria-current='page']")).ToHaveTextAsync("Dialog");
            Assert.EndsWith(Components + "/dialog/", Page.Url, StringComparison.Ordinal);
        });

        await StepAsync("its first example runs over its code: the dialog opens, takes the focus, and Escape gives it back", async () =>
        {
            var example = Page.Locator("[data-example='dialog-demo']");
            var trigger = example.GetByRole(AriaRole.Button, new() { Name = "Open Dialog" });
            await Expect(Page.Locator("[data-slot='example']", new() { Has = example }).Locator("pre")).ToContainTextAsync("Ui.DialogTrigger");

            await trigger.ClickAsync();
            var dialog = Page.GetByRole(AriaRole.Dialog, new() { Name = "Edit profile" });
            await Expect(dialog).ToBeVisibleAsync();
            Assert.True(await dialog.EvaluateAsync<bool>("e => e.contains(document.activeElement)"), "the open dialog has no focus in it.");
            await Page.Keyboard.PressAsync("Escape");

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(trigger).ToBeFocusedAsync();
        });

        await StepAsync("a section of the page is a link beside it, and its address", async () =>
        {
            await Page.GetByRole(AriaRole.Navigation, new() { Name = "On this page" }).GetByRole(AriaRole.Link, new() { Name = "Scrollable Content" }).ClickAsync();

            await Expect(Page.Locator("#scrollable-content")).ToBeInViewportAsync();
            Assert.EndsWith(Components + "/dialog/#scrollable-content", Page.Url, StringComparison.Ordinal);
        });

        await StepAsync("back leaves the section, back again the page, and forward returns to it", async () =>
        {
            await Page.GoBackAsync();
            await Expect(Heading).ToHaveTextAsync("Dialog");
            await Page.GoBackAsync();
            await Expect(Heading).ToHaveTextAsync("Button");
            await Expect(Menu.Locator("a[aria-current='page']")).ToHaveTextAsync("Button");

            await Page.GoForwardAsync();

            await Expect(Heading).ToHaveTextAsync("Dialog");
            await Expect(Page.Locator("[data-example='dialog-demo']")).ToBeVisibleAsync();
            await AssertNoGlobalCrashAsync();
        });
    });

    [Fact]
    public Task The_moon_turns_the_page_its_examples_and_its_code_dark_and_light_again() => RunAsync(async () =>
    {
        await OpenKitPageAsync("card", "Card");
        var card = Page.Locator("[data-example='card-demo'] [data-slot='card']");
        var code = Page.Locator("[data-slot='example']", new() { Has = card }).Locator("pre");
        Assert.True(await LightnessAsync(card) > 0.9, "the card of a light page is not light.");

        await Page.Locator("header button[data-appearance-toggle]").ClickAsync();
        await Expect(Page.Locator("html")).ToHaveClassAsync(Dark());
        var (darkCard, darkCode) = (await LightnessAsync(card), await LightnessAsync(code));
        await Page.Locator("header button[data-appearance-toggle]").ClickAsync();
        await Expect(Page.Locator("html")).Not.ToHaveClassAsync(Dark());

        Assert.True(darkCard < 0.3, $"the card of a dark page has the lightness {darkCard}.");
        Assert.True(darkCode < 0.4, $"the code of a dark page has the lightness {darkCode}.");
        Assert.True(await LightnessAsync(card) > 0.9, "the card did not turn light again.");
    });

    [Fact]
    public Task On_a_phone_the_menu_is_a_sheet_that_closes_when_a_page_is_chosen_and_nothing_scrolls_sideways() => RunAsync(() => OnAPhoneAsync(async () =>
    {
        await OpenKitPageAsync("button", "Button");
        await Expect(Menu).ToBeHiddenAsync();
        Assert.Equal(0, await Page.EvaluateAsync<int>(Sideways));

        await Page.GetByRole(AriaRole.Button, new() { Name = "Components" }).TapAsync();
        var sheet = Page.GetByRole(AriaRole.Dialog, new() { Name = "Components" });
        await Expect(sheet).ToBeVisibleAsync();
        await sheet.GetByLabel("Search components").FillAsync("sidebar");
        await sheet.GetByRole(AriaRole.Link, new() { Name = "Sidebar", Exact = true }).TapAsync();

        await Expect(Heading).ToHaveTextAsync("Sidebar");
        await Expect(sheet).ToBeHiddenAsync();
        Assert.Equal(0, await Page.EvaluateAsync<int>(Sideways));
        await AssertNoGlobalCrashAsync();
    }));

    [Fact]
    public Task A_toast_of_an_example_is_the_kits_own_and_can_be_closed_over_an_open_sheet() => RunAsync(() => OnAPhoneAsync(async () =>
    {
        await OpenKitPageAsync("toast", "Toast");
        var toast = Page.Locator("[data-kit] [data-slot='toast']:not([data-rask-managed])");
        await Page.EvaluateAsync("() => window.dispatchEvent(new Event('blur'))"); // toasts wait while the reader is in another window

        await StepAsync("the example's toast is drawn by the kit's sheet, on the kit's ground", async () =>
        {
            await Page.Locator("[data-example='toast-demo']").GetByRole(AriaRole.Button, new() { Name = "Show Toast" }).TapAsync();

            await Expect(toast).ToContainTextAsync("Event created");
            Assert.True(await toast.EvaluateAsync<bool>("e => parseFloat(getComputedStyle(e).borderRadius) > 0 && getComputedStyle(e).backgroundColor !== 'rgba(0, 0, 0, 0)'"), "the toast has no look of the kit's.");
        });

        await StepAsync("a sheet opens under it, and its cross closes the toast alone", async () =>
        {
            await Page.GetByRole(AriaRole.Button, new() { Name = "Components" }).TapAsync();
            var sheet = Page.GetByRole(AriaRole.Dialog, new() { Name = "Components" });
            await Expect(sheet).ToBeVisibleAsync();
            await Expect(toast).ToBeVisibleAsync();

            await toast.Locator("[data-slot='toast-close']").TapAsync();

            await Expect(toast).ToBeHiddenAsync();
            await Expect(sheet).ToBeVisibleAsync();
        });

        await AssertNoGlobalCrashAsync();
    }));

    private async Task OpenKitPageAsync(string name, string heading)
    {
        await Page.GotoAsync($"{Components}/{name}/");
        await Expect(Heading).ToHaveTextAsync(heading);
        await WaitForInteractiveAsync();
    }

    // How light what stands under it is, 0 to 1: the first ground of its own among it and what holds it, drawn on a pixel, whatever space the colour is written in.
    private static Task<double> LightnessAsync(ILocator of) => of.EvaluateAsync<double>("""
        e => {
          const pen = Object.assign(document.createElement('canvas'), { width: 1, height: 1 }).getContext('2d', { willReadFrequently: true });
          for (let at = e; at; at = at.parentElement) {
            pen.clearRect(0, 0, 1, 1);
            pen.fillStyle = getComputedStyle(at).backgroundColor;
            pen.fillRect(0, 0, 1, 1);
            const [r, g, b, a] = pen.getImageData(0, 0, 1, 1).data;
            if (a === 255) { return (r + g + b) / 765; }
          }
          return 1;
        }
        """);

    [GeneratedRegex(@"(^|\s)dark(\s|$)")]
    private static partial Regex Dark();
}
