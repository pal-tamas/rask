using System.Globalization;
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

        await StepAsync("the bell counts the running import and opens on its bar beside a failed and a done job", async () =>
        {
            await BellOpensOnTheRunningImportAsync();

            // Put away, so its flyout covers nothing the next steps press.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(Page.Locator("[data-ui-work-flyout]")).ToBeHiddenAsync();
        });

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

        await StepAsync("the bell counts the running import and opens on its bar beside a failed and a done job, inside the phone's width", async () =>
        {
            // The home page, loaded as the desktop journey loads it: the bell's count is of the work the demo has running there.
            await Page.GotoAsync($"{BaseUrl}/demo/app-frame/");
            await WaitForInteractiveAsync();

            await BellOpensOnTheRunningImportAsync();
        });
    });

    private async Task BellOpensOnTheRunningImportAsync()
    {
        var bell = Page.Locator("[data-ui-work-bell]");
        await Expect(Page.Locator("[data-ui-work-count]")).ToHaveTextAsync("1", new() { Timeout = 15_000 });
        var listed = Page.Locator("[data-testid='af-work'] [role=progressbar]");
        var first = int.Parse(await listed.GetAttributeAsync("aria-valuenow") ?? "0", CultureInfo.InvariantCulture);

        await bell.ClickAsync();

        var flyout = Page.Locator("[data-ui-work-flyout]");
        await Expect(flyout.Locator("[data-ui-work]")).ToHaveCountAsync(3);
        await Expect(flyout.Locator("[data-ui-work=failed]")).ToContainTextAsync("Failed");
        await Expect(flyout.Locator("[data-ui-work=done]")).ToContainTextAsync("Done");
        await Expect(listed).Not.ToHaveAttributeAsync("aria-valuenow", first.ToString(CultureInfo.InvariantCulture), new() { Timeout = 15_000 });
        Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > innerWidth"));
    }

    [GeneratedRegex("/demo/app-frame/drivers/?\\?status=active$")]
    private static partial Regex ActiveDrivers();
}
