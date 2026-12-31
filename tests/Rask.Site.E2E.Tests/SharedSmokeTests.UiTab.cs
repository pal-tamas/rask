using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

public abstract partial class SharedSmokeTests
{
    /// <summary>
    ///     The UI tab, the way a reader finds it: the bar's "UI" from a docs page, a component in its own sidebar, and
    ///     Back twice to the docs page the walk left — all inside the app, which the journey's sentinel proves.
    /// </summary>
    protected async Task WalkUiTabAsync()
    {
        var docsPage = Page.Url;
        var tab = Page.Locator("header.app-navbar a.ui-tab");
        var docsTab = Page.Locator("header.app-navbar a.docs-tab");
        await Expect(tab).Not.ToHaveAttributeAsync("aria-current", "page");
        await Expect(docsTab).ToHaveAttributeAsync("aria-current", "page");

        await tab.ClickAsync();
        await Expect(Page.Locator("main h1")).ToContainTextAsync("Rask.Ui",
            new LocatorAssertionsToContainTextOptions { Timeout = 30_000 });
        await Expect(tab).ToHaveAttributeAsync("aria-current", "page");
        await Expect(docsTab).Not.ToHaveAttributeAsync("aria-current", "page");
        await Expect(Page.Locator(".side-nav")).ToHaveCountAsync(0);

        // The menu beside the pages, and the router lights the row of the one being read.
        var menu = Page.Locator("aside[aria-label='Components']");
        await menu.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Button", Exact = true }).ClickAsync();
        await Expect(Page.Locator("main h1")).ToHaveTextAsync("Button",
            new LocatorAssertionsToHaveTextOptions { Timeout = 30_000 });
        await Expect(menu.Locator("a[aria-current='page']")).ToHaveTextAsync("Button");
        await Expect(Page.Locator("[data-example='button-demo'] [data-slot='button']")).ToHaveCountAsync(2);
        await Expect(Page.Locator("#api-reference")).ToHaveCountAsync(1);
        await Expect(tab).ToHaveAttributeAsync("aria-current", "page");
        await AssertNoGlobalCrashAsync();

        await Page.GoBackAsync();
        await Expect(Page.Locator("main h1")).ToContainTextAsync("Rask.Ui",
            new LocatorAssertionsToContainTextOptions { Timeout = 30_000 });

        await Page.GoBackAsync();
        await Expect(Page.Locator(".side-nav")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 30_000 });
        Assert.Equal(docsPage, Page.Url);
        await Expect(tab).Not.ToHaveAttributeAsync("aria-current", "page");
        await Expect(docsTab).ToHaveAttributeAsync("aria-current", "page");
        await AssertNoGlobalCrashAsync();
    }
}
