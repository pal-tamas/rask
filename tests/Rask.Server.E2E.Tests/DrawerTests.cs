using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>A drawer in a browser (rask-hooks/drawer.ts): it follows the finger, rests at its heights, and steps back behind one opened from it.</summary>
public sealed class DrawerTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Popups = "[...document.querySelectorAll('[data-slot=drawer-popup]')].filter(p => p.checkVisibility())";
    private const string Still = Popups + ".every(p => p.getAnimations().length === 0)";
    private const string Height = "innerHeight - Math.round(" + Popups + "[0].getBoundingClientRect().top)";

    [Fact]
    public async Task It_rests_at_its_heights_and_a_swipe_past_the_lowest_puts_it_away()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/drawer-snap-points", 390);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Open Snap Drawer" }).ClickAsync();

        await Until(page, $"{Popups}.length === 1 && {Still} && {Height} === 496");
        await journey.StepAsync("up to the whole of it", async () =>
        {
            await Drag(page, -250);
            await Until(page, $"{Still} && {Popups}[0].hasAttribute('data-expanded')");
        });
        await journey.StepAsync("back to the first", async () =>
        {
            await Drag(page, 250);
            await Until(page, $"{Still} && {Height} === 496 && !{Popups}[0].hasAttribute('data-expanded')");
        });
        await journey.StepAsync("and away", async () =>
        {
            await Drag(page, 400);
            await Until(page, $"{Popups}.length === 0");
        });
    }

    [Fact]
    public async Task One_behind_another_steps_back_and_comes_forward_again()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/drawer-nested", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Open Drawer" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Open Nested Drawer" }).ClickAsync();

        await Until(page, $"{Popups}.length === 2 && {Still} && Math.abs({Popups}[0].getBoundingClientRect().width - 384 * 0.95) < 1");
        await page.Mouse.ClickAsync(100, 400);

        await Until(page, $"{Popups}.length === 1 && {Still} && {Popups}[0].getBoundingClientRect().width === 384 && !{Popups}[0].hasAttribute('data-nested-drawer-open')");
    }

    [Fact]
    public async Task One_that_is_not_modal_leaves_the_page_in_use_and_goes_on_Escape()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/drawer-non-modal", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Non Modal" }).ClickAsync();
        await Until(page, $"{Popups}.length === 1 && {Still}");

        await page.Mouse.ClickAsync(100, 400);
        await Until(page, $"{Popups}.length === 1 && !document.elementFromPoint(100, 400).closest('.ui-modal')");
        await page.Keyboard.PressAsync("Escape");

        await Until(page, $"{Popups}.length === 0");
    }

    private async Task<Journey> Open(SampleApp app, string path, int width)
    {
        var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(DrawerTests), new() { ViewportSize = new() { Width = width, Height = 900 }, Locale = "en-GB" });
        await journey.Page.GotoAsync(app.BaseUrl + path);
        return journey;
    }

    // By its bar, and held still at the end: it is put down, not thrown.
    private static async Task Drag(IPage page, int by)
    {
        var bar = (await page.Locator("[data-slot=drawer-swipe-handle]").BoundingBoxAsync())!;
        var (x, y) = (bar.X + (bar.Width / 2), bar.Y + (bar.Height / 2));
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.MoveAsync(x, y + by, new() { Steps = 10 });
        await page.WaitForTimeoutAsync(1000);
        await page.Mouse.UpAsync();
    }

    private static Task Until(IPage page, string holds) => page.WaitForFunctionAsync($"() => Boolean({holds})");
}
