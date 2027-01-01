using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The cards of the home page under a reader's hand. No .NET runs there, and everything on them that opens, turns or is chosen does.</summary>
public sealed class FrontCardsTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    private Task<string> GroundAsync(ILocator of) => of.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");

    [Fact]
    public Task A_dialog_a_menu_a_select_and_the_choices_work_with_no_app_running() => RunAsync(async () =>
    {
        var runtime = 0;
        Page.Request += (_, request) => runtime += request.Url.Contains("/_framework/", StringComparison.Ordinal) ? 1 : 0;
        await Page.GotoAsync("/");
        await WaitForInteractiveAsync();

        await StepAsync("the dialog opens, takes the focus and closes", async () =>
        {
            await Page.GetByRole(AriaRole.Button, new() { Name = "Alert Dialog", Exact = true }).ClickAsync();
            var dialog = Page.GetByRole(AriaRole.Alertdialog);
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Allow", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("the menu opens by its button and closes by Escape", async () =>
        {
            await Page.GetByRole(AriaRole.Button, new() { Name = "Open quick actions" }).ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Menuitem)).ToHaveCountAsync(4);
            await Page.Keyboard.PressAsync("Escape");
            await Expect(Page.GetByRole(AriaRole.Menuitem)).ToHaveCountAsync(0);
        });

        await StepAsync("a row picked in the select is what it says, by hand and by keyboard, and it opens on it again", async () =>
        {
            var select = Page.GetByRole(AriaRole.Combobox).Filter(new() { HasText = "Main Checking", Visible = true });
            var name = await select.GetAttributeAsync("id");
            var box = Page.Locator("#" + name);
            await box.ClickAsync();
            await Page.GetByRole(AriaRole.Option).Filter(new() { HasText = "Business" }).ClickAsync();
            await Expect(box).ToContainTextAsync("Business");
            await Expect(Page.GetByRole(AriaRole.Listbox)).ToHaveCountAsync(0);

            await box.ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Option, new() { Selected = true })).ToContainTextAsync("Business");
            await Expect(Page.GetByRole(AriaRole.Option).Locator(".ui-select-item-indicator:visible")).ToHaveCountAsync(1);
            await Page.Keyboard.PressAsync("ArrowUp");
            await Page.Keyboard.PressAsync("Enter");
            await Expect(box).ToContainTextAsync("Main Checking");
        });

        await StepAsync("the radio, the box and the switch turn", async () =>
        {
            await Page.GetByRole(AriaRole.Radio, new() { Name = "Banana" }).ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Radio, new() { Name = "Banana" })).ToBeCheckedAsync();
            await Expect(Page.GetByRole(AriaRole.Radio, new() { Name = "Apple" })).Not.ToBeCheckedAsync();
            await Page.GetByRole(AriaRole.Checkbox, new() { Name = "Enable email alerts" }).ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Checkbox, new() { Name = "Enable email alerts" })).Not.ToBeCheckedAsync();
            await Page.GetByRole(AriaRole.Switch, new() { Name = "Enable compact notifications" }).ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Switch, new() { Name = "Enable compact notifications" })).Not.ToBeCheckedAsync();
        });

        Assert.Equal(0, runtime);
    });

    [Theory]
    [InlineData(ColorScheme.Light)]
    [InlineData(ColorScheme.Dark)]
    public Task The_cards_stand_on_the_ground_of_either_theme_and_nothing_scrolls_sideways(ColorScheme scheme) => RunAsync(async () =>
    {
        await Page.EmulateMediaAsync(new() { ColorScheme = scheme });
        foreach (var (width, height, columns) in new[] { (390, 844, 1), (820, 1000, 2), (1280, 800, 3), (1440, 900, 4) })
        {
            await Page.SetViewportSizeAsync(width, height);
            await Page.GotoAsync("/");

            var card = Page.Locator("main [data-slot='card']").First;
            await Expect(card).ToBeVisibleAsync();
            var light = await card.EvaluateAsync<double>("e => { const c = document.createElement('canvas').getContext('2d'); c.fillStyle = getComputedStyle(e).backgroundColor; c.fillRect(0, 0, 1, 1); return c.getImageData(0, 0, 1, 1).data[0]; }");

            Assert.True(scheme == ColorScheme.Dark ? light < 80 : light > 240, $"a card is {await GroundAsync(card)} at {width} in {scheme}.");
            Assert.Equal(columns, await Page.EvaluateAsync<int>("() => new Set([...document.querySelectorAll(\"main a[href*='/ui/cards/']\")].map(a => a.parentElement).filter(e => e.checkVisibility()).map(e => Math.round(e.getBoundingClientRect().left))).size"));
            Assert.Equal(0, await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth"));
        }
    });

    [Fact]
    public Task The_way_to_a_cards_code_is_there_for_the_keyboard_and_lands_on_that_card() => RunAsync(async () =>
    {
        await Page.GotoAsync("/");
        var link = Page.Locator("a[href$='/ui/cards/#transfer-funds']:visible");
        await link.FocusAsync();
        await Expect(link).ToHaveCSSAsync("opacity", "1");
        await Page.Keyboard.PressAsync("Enter");

        var card = Page.Locator("#transfer-funds");
        await Expect(card).ToBeInViewportAsync();
        await Expect(card.Locator("pre")).ToContainTextAsync("Ui.Select");
        Assert.EndsWith("/ui/cards/#transfer-funds", Page.Url, StringComparison.Ordinal);
    });

    [Fact]
    public Task Every_address_the_page_leads_to_on_the_site_is_there() => RunAsync(async () =>
    {
        await Page.GotoAsync("/");
        var addresses = await Page.EvaluateAsync<string[]>("() => [...new Set([...document.querySelectorAll('a[href]')].map(a => a.href.split('#')[0]).filter(a => a.startsWith(location.origin)))]");
        Assert.NotEmpty(addresses);

        foreach (var address in addresses)
        {
            var answer = await Page.APIRequest.GetAsync(address);
            Assert.True(answer.Ok, $"{address} answers {answer.Status}.");
        }
    });
}
