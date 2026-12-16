using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The app layout recipe in a browser: the page frames its demo app laid out of Flux's parts, a record's own
///     breadcrumbs lead back to its list as it was left, the profile menu's sign-out is one press with no question, and a
///     phone slides the menu in from the header — a journey on a desktop and one on a phone.
/// </summary>
public sealed partial class UiKitAppFrameTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task On_a_desktop_the_demo_app_leads_back_to_a_list_as_it_was_left_and_signs_out_in_one_press() => RunAsync(async () =>
    {
        await StepAsync("the app layout page frames its demo app, drawn whole", async () =>
        {
            await OpenUiPageAsync("app-frame", "App layout");
            var example = Page.Locator("[data-testid='ui-app-frame']");
            await example.ScrollIntoViewIfNeededAsync();

            var frame = example.FrameLocator("iframe");

            await Expect(frame.Locator("[data-ui-main] h1")).ToHaveTextAsync("Good afternoon, Mara", new() { Timeout = 30_000 });
            await Expect(frame.Locator("[data-ui-sidebar-nav] [aria-current='page']").First).ToHaveTextAsync("Home");
            await Expect(frame.Locator("[data-ui-sidebar-profile]")).ToContainTextAsync("Mara Lind");
        });

        // The demo as a page of its own; every step after this one moves inside it.
        await Page.SetViewportSizeAsync(1280, 800);
        await Page.GotoAsync($"{BaseUrl}/demo/app-frame/");
        await WaitForInteractiveAsync();

        await StepAsync("a record's own breadcrumbs go back to the list as it was left", async () =>
        {
            await Page.Locator("[data-ui-sidebar-nav] a", new() { HasText = "Drivers" }).ClickAsync();
            await Page.GetByRole(AriaRole.Tab, new() { Name = "Active" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(ActiveDrivers(), new() { Timeout = 15_000 });

            await Page.Locator("[data-testid='af-driver-ada']").ClickAsync();

            var trail = Page.Locator("[data-ui-main] [data-ui-breadcrumbs-item]");
            await Expect(trail.Last).ToHaveTextAsync("Ada Lovelace", new() { Timeout = 15_000 });
            await trail.Nth(1).GetByRole(AriaRole.Link, new() { Name = "Drivers" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(ActiveDrivers(), new() { Timeout = 15_000 });
            await Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Active" })).ToHaveAttributeAsync("aria-selected", "true");
        });

        await StepAsync("the record's own back button goes to the list as it was left", async () =>
        {
            await Page.Locator("[data-testid='af-driver-ada']").ClickAsync();
            await Expect(Page.Locator("[data-ui-main] h1")).ToHaveTextAsync("Ada Lovelace", new() { Timeout = 15_000 });

            await Page.Locator("[data-testid='af-back']").ClickAsync();

            await Expect(Page).ToHaveURLAsync(ActiveDrivers(), new() { Timeout = 15_000 });
            await Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Active" })).ToHaveAttributeAsync("aria-selected", "true");
        });

        await StepAsync("the profile menu signs out in one press, asking nothing", async () =>
        {
            await Page.Locator("[data-ui-sidebar-profile]").ClickAsync();

            await Page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();

            // The demo keeps no accounts: its sign-out goes back to the page the demo is on, with no dialog first.
            await Expect(Page).ToHaveURLAsync(new Regex("/ui/app-frame/?$"), new() { Timeout = 15_000 });
            await Expect(Page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        });
    });

    [Fact]
    public Task On_a_phone_a_page_names_its_group_in_its_breadcrumbs_and_the_header_slides_the_menu_in() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync($"{BaseUrl}/demo/app-frame/vehicles/");
        await WaitForInteractiveAsync();
        var trail = Page.Locator("[data-ui-main] [data-ui-breadcrumbs-item]");

        await StepAsync("a row in a group names the group in the page's breadcrumbs", async () =>
        {
            await Expect(trail).ToHaveCountAsync(3, new() { Timeout = 15_000 });
            await Expect(trail.Nth(1)).ToHaveTextAsync("Fleet");
            await Expect(trail.Nth(2)).ToHaveTextAsync("Vehicles");
        });

        await StepAsync("the header slides the menu in", async () =>
        {
            var sidebar = Page.Locator("[data-ui-sidebar]");
            await Expect(sidebar).Not.ToBeInViewportAsync(new() { Timeout = 15_000 });

            await Page.Locator("[data-ui-header] [data-ui-sidebar-toggle]").ClickAsync();

            await Expect(sidebar).ToBeInViewportAsync(new() { Timeout = 15_000 });
        });
    });

    [GeneratedRegex("/demo/app-frame/drivers/?\\?status=active$")]
    private static partial Regex ActiveDrivers();
}
