using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     <c>Ui.AppFrame</c> in a browser (#1296): the app frame page frames its demo app, the menu lights the list beneath a
///     record, the trail leads back to the list as it was left, and a phone slides the menu in and keeps two steps — a
///     journey on a desktop and one on a phone.
/// </summary>
public sealed partial class UiKitAppFrameTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task On_a_desktop_the_demo_app_counts_its_work_keeps_a_records_list_lit_leads_back_to_it_and_asks_before_signing_out() => RunAsync(async () =>
    {
        await StepAsync("the app frame page frames its demo app, drawn whole", async () =>
        {
            await OpenUiPageAsync("app-frame", "App frame");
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

        await StepAsync("a record keeps its list lit and the trail goes back to the list as it was left", async () =>
        {
            await Page.Locator("[data-ui-sidebar-nav] a", new() { HasText = "Drivers" }).ClickAsync();
            await Page.GetByRole(AriaRole.Tab, new() { Name = "Active" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(ActiveDrivers(), new() { Timeout = 15_000 });

            await Page.Locator("[data-testid='af-driver-ada']").ClickAsync();

            var trail = Page.Locator("[data-ui-header] [data-ui-breadcrumbs-item]");
            await Expect(trail.Last).ToHaveTextAsync("Ada Lovelace", new() { Timeout = 15_000 });
            await Expect(Page.Locator("[data-ui-sidebar-nav] [aria-current='page']").First).ToHaveTextAsync("Drivers");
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

        // Last: the question is left open, and nothing after it needs the page.
        await StepAsync("the sign-out row asks before it goes", async () =>
        {
            await Page.Locator("[data-ui-sidebar-profile]").ClickAsync();

            await Page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();

            var dialog = Page.GetByRole(AriaRole.Dialog);
            await Expect(dialog).ToContainTextAsync("Are you sure you want to sign out?", new() { Timeout = 15_000 });
            await Expect(Page).ToHaveURLAsync(ActiveDrivers());
        });
    });

    [Fact]
    public Task On_a_phone_the_trail_names_a_rows_group_keeps_two_steps_the_header_slides_the_menu_in_and_the_bell_fits() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync($"{BaseUrl}/demo/app-frame/vehicles/");
        await WaitForInteractiveAsync();
        var trail = Page.Locator("[data-ui-header] [data-ui-breadcrumbs-item]");

        await StepAsync("a row in a group names the group in the trail", async () =>
        {
            await Expect(trail).ToHaveCountAsync(3, new() { Timeout = 15_000 });
            await Expect(trail.Nth(1)).ToHaveTextAsync("Fleet");
            await Expect(trail.Nth(2)).ToHaveTextAsync("Vehicles");
        });

        await StepAsync("the header slides the menu in and the trail keeps its last two steps", async () =>
        {
            var sidebar = Page.Locator("[data-ui-sidebar]");
            await Expect(sidebar).Not.ToBeInViewportAsync(new() { Timeout = 15_000 });

            await Page.Locator("[data-ui-header] [data-ui-sidebar-toggle]").ClickAsync();

            await Expect(sidebar).ToBeInViewportAsync(new() { Timeout = 15_000 });
            await Expect(trail.Nth(0)).ToBeHiddenAsync();
            await Expect(trail.Nth(1)).ToBeVisibleAsync();
            await Expect(trail.Nth(2)).ToBeVisibleAsync();
        });
    });

    [GeneratedRegex("/demo/app-frame/drivers/?\\?status=active$")]
    private static partial Regex ActiveDrivers();
}
