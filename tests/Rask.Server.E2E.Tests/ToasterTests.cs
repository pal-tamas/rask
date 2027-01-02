using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The corner the toasts stand in (rask-hooks/toaster.ts), over the sample's own pages: how they lie behind each other, how a swipe and the
///     keyboard put them away, and what stays in reach while a dialog is open.
/// </summary>
public sealed class ToasterTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The toasts the page has, the newest first; a copy on its way out is the browser's.
    private const string Toasts = "[...document.querySelectorAll('[data-slot=toast]:not([data-rask-managed])')].filter(t => t.style.display !== 'none')";
    private const string CannotMove = "delete Element.prototype.moveBefore; delete Document.prototype.moveBefore; delete DocumentFragment.prototype.moveBefore;";
    private const string Still = "[...document.querySelectorAll('[data-slot=toast]')].every(t => t.getAnimations().length === 0)";

    [Fact]
    public async Task They_lie_behind_each_other_and_open_out_under_the_pointer()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/toast-types", 1280);
        var page = journey.Page;

        await journey.StepAsync("three are seen, each 12 px over the one in front, and the fourth is not", async () =>
        {
            foreach (var kind in new[] { "Default", "Success", "Info", "Warning" })
            {
                await page.GetByRole(AriaRole.Button, new() { Name = kind, Exact = true }).ClickAsync();
                await Hold(page);
            }

            await Until(page, $"{Toasts}.length === 4 && {Still}");
            await Until(page, $"{Toasts}.map(t => t.inert).join() === 'false,false,false,true'");
            await Until(page, $"(t => t[0] - t[1] === 12 && t[1] - t[2] === 12)({Toasts}.map(t => Math.round(t.getBoundingClientRect().top)))");
        });

        await journey.StepAsync("under the pointer they stand one over the other", async () =>
        {
            await page.Locator("[data-slot=toast]").First.HoverAsync();

            await Until(page, $"(t => t[0].top - t[1].bottom === 12 && t[1].top - t[2].bottom === 12)({Toasts}.map(t => t.getBoundingClientRect()).map(b => ({{ top: Math.round(b.top), bottom: Math.round(b.bottom) }})))");
        });

        await journey.StepAsync("the cross puts one away, and the fourth is seen", async () =>
        {
            await page.Locator("[data-slot=toast-close]").First.ClickAsync();

            await Until(page, $"document.querySelectorAll('[data-slot=toast]').length === 3 && {Toasts}.every(t => !t.inert)");
        });
    }

    // The page says it as Ui.Toaster.Position does; what the words do is the sheet's and the script's.
    [Fact]
    public async Task At_the_top_they_lie_and_open_out_downwards_and_a_swipe_up_puts_one_away()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/toast-types", 1280);
        var page = journey.Page;
        await page.EvaluateAsync("(v => { v.dataset.position = 'top-center'; v.style.cssText += ';left:1rem;right:1rem;margin-inline:auto'; })(document.querySelector('[data-slot=toast-viewport]'))");

        await journey.StepAsync("in the middle of the top edge, each 12 px under the one in front", async () =>
        {
            foreach (var kind in new[] { "Default", "Success", "Info" })
            {
                await page.GetByRole(AriaRole.Button, new() { Name = kind, Exact = true }).ClickAsync();
                await Hold(page);
            }

            await Until(page, $"{Toasts}.length === 3 && {Still}");
            await Until(page, $"(b => Math.round(b.top) === 16 && Math.abs(b.left + b.width / 2 - document.documentElement.clientWidth / 2) < 1)({Toasts}[0].getBoundingClientRect())");
            await Until(page, $"(b => b[1] - b[0] === 12 && b[2] - b[1] === 12)({Toasts}.map(t => Math.round(t.getBoundingClientRect().bottom)))");
        });

        await journey.StepAsync("under the pointer they stand one under the other", async () =>
        {
            await page.Locator("[data-slot=toast]").First.HoverAsync();

            await Until(page, $"(t => t[1].top - t[0].bottom === 12 && t[2].top - t[1].bottom === 12)({Toasts}.map(t => t.getBoundingClientRect()).map(b => ({{ top: Math.round(b.top), bottom: Math.round(b.bottom) }})))");
        });

        await journey.StepAsync("a swipe up puts the first one away, and one down does not", async () =>
        {
            await Swipe(60);
            await Until(page, $"{Toasts}.length === 3 && {Still}");
            await Swipe(-60);
            await Until(page, $"{Toasts}.length === 2");
        });

        async Task Swipe(int by)
        {
            var box = (await page.Locator("[data-slot=toast]").First.BoundingBoxAsync())!;
            await page.Mouse.MoveAsync(box.X + 40, box.Y + 12);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(box.X + 40, box.Y + 12);
            await page.Mouse.MoveAsync(box.X + 40, box.Y + 12 + by, new() { Steps = 8 });
            await page.Mouse.UpAsync();
        }
    }

    [Theory]
    [InlineData("to the left", -120, 0, false)]
    [InlineData("up", 0, -90, false)]
    [InlineData("to the right", 90, 0, true)]
    [InlineData("down", 0, 60, true)]
    public async Task A_swipe_puts_it_away_to_the_right_and_down_and_nowhere_else(string way, int x, int y, bool goes)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/toast-types", 390);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Info" }).ClickAsync();
        await Hold(page);
        await Until(page, $"{Toasts}.length === 1 && {Still}");
        var box = (await page.Locator("[data-slot=toast]").BoundingBoxAsync())!;

        await journey.StepAsync($"swiped {way}", async () =>
        {
            var (fromX, fromY) = (box.X + 40, box.Y + 12);
            await page.Mouse.MoveAsync(fromX, fromY);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(fromX, fromY);
            await page.Mouse.MoveAsync(fromX + x, fromY + y, new() { Steps = 8 });
            await page.Mouse.UpAsync();
        });

        await Until(page, goes ? "!document.querySelector('[data-slot=toast]')" : $"{Still} && Math.abs({Toasts}[0].getBoundingClientRect().left - {Js(box.X)}) < 1 && Math.abs({Toasts}[0].getBoundingClientRect().top - {Js(box.Y)}) < 1");
    }

    [Fact]
    public async Task F6_goes_to_them_and_Escape_puts_one_away_and_goes_back()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/toast-types", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Error" }).ClickAsync();
        await Hold(page);
        await Until(page, $"{Toasts}.length === 1 && {Still}");

        await journey.StepAsync("F6 and Tab", async () =>
        {
            await page.Keyboard.PressAsync("F6");
            await Until(page, "document.activeElement.dataset.slot === 'toast-viewport'");
            await page.Keyboard.PressAsync("Tab");
            await Until(page, "document.activeElement.dataset.slot === 'toast'");
        });

        await journey.StepAsync("Escape", async () =>
        {
            await page.Keyboard.PressAsync("Escape");
            await Until(page, "!document.querySelector('[data-slot=toast]') && document.activeElement.textContent === 'Error'");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // an engine that can't move an element as it is takes it out and puts it in
    public async Task Over_a_dialog_a_toast_can_be_pressed_closed_and_reached_by_the_keyboard(bool canMove)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/refusals", 1280, canMove ? null : CannotMove);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Edit" }).ClickAsync();
        var refused = page.GetByRole(AriaRole.Button, new() { Name = "Refused" });

        await journey.StepAsync("its button is pressed, and the dialog stays", async () =>
        {
            await refused.ClickAsync();
            await Hold(page);
            await Until(page, "document.querySelector('dialog[open]').contains(document.querySelector('[role=alert]'))");
            await page.Locator("[data-slot=toast-action]").ClickAsync();

            await Until(page, $"{Toasts}.length === 0 && document.querySelector('dialog[open]')");
        });

        await journey.StepAsync("Escape on it puts it away, and no more", async () =>
        {
            await refused.ClickAsync();
            await Hold(page);
            await Until(page, $"{Toasts}.length === 1");
            await page.Keyboard.PressAsync("F6");
            await page.Keyboard.PressAsync("Tab");
            await Until(page, "document.activeElement.dataset.slot === 'toast'");
            await page.Keyboard.PressAsync("Escape");

            await Until(page, $"{Toasts}.length === 0 && document.querySelector('dialog[open]') && document.activeElement.textContent === 'Refused'");
        });

        await journey.StepAsync("Escape in the dialog closes the dialog, and what was said stays", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
            await Hold(page);
            await page.GetByText("Saved 2 times").WaitForAsync(); // the refusal's own button was one of them
            await page.Keyboard.PressAsync("Escape");

            await Until(page, $"!document.querySelector('dialog[open]') && {Toasts}.length === 1 && {Toasts}[0].checkVisibility() && !{Toasts}[0].closest('dialog')");
        });
    }

    [Fact]
    public async Task The_toasts_are_back_where_the_page_drew_them_when_a_script_takes_out_the_dialog_they_stand_in()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/refusals", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Edit" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Refused" }).ClickAsync();
        await Hold(page);
        await Until(page, "document.querySelector('dialog[open]').contains(document.querySelector('[data-rask-toaster]'))");

        await page.EvaluateAsync("() => document.querySelector('dialog[open]').remove()");

        await Until(page, $"{Toasts}.length === 1 && {Toasts}[0].checkVisibility() && !{Toasts}[0].closest('dialog')");
    }

    [Theory]
    [InlineData("home")]
    [InlineData("away")]
    public async Task A_page_whose_toasts_cannot_be_moved_is_drawn_all_the_same_and_so_are_the_ones_after_it(string way)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/refusals", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Edit" }).ClickAsync();
        await page.EvaluateAsync("way => { __raskHookSeam.lent[way] = () => { throw new Error('not to be moved'); }; }", way);

        await page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await page.GetByText("Saved 1 times").WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await page.GetByText("Saved 2 times").WaitForAsync();

        Assert.Equal(0, await page.EvaluateAsync<int>("() => __raskWritten.depth"));
        await Until(page, "!document.documentElement.hasAttribute('data-rask-busy')"); // each frame was carried out to its end: its answer too
    }

    [Fact]
    public async Task The_focus_a_toast_gets_back_after_a_render_is_nobodys_action()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/refusals", 1280, CannotMove);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Edit" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Refused" }).ClickAsync();
        await Hold(page);
        await page.Keyboard.PressAsync("F6");
        await page.Keyboard.PressAsync("Tab");
        await Until(page, "document.activeElement.dataset.slot === 'toast'");
        await page.EvaluateAsync("() => { window.focused = []; addEventListener('focusin', e => focused.push([e.target.dataset.slot, __raskHookSeam.unasked].join()), true); }");

        await page.EvaluateAsync("() => [...document.querySelectorAll('dialog[open] button')].find(b => b.textContent === 'Save').click()");
        await page.GetByText("Saved 1 times").WaitForAsync();

        await Until(page, "focused.length > 0 && document.activeElement.dataset.slot === 'toast'");
        Assert.All(await page.EvaluateAsync<string[]>("() => focused"), focus => Assert.Equal("toast,1", focus));
    }

    private async Task<Journey> Open(SampleApp app, string path, int width, string? script = null)
    {
        var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(ToasterTests), new() { ViewportSize = new() { Width = width, Height = 900 }, Locale = "en-GB" });
        if (script is not null)
        {
            await journey.Page.AddInitScriptAsync(script);
        }

        await journey.Page.GotoAsync(app.BaseUrl + path);
        return journey;
    }

    // A window left alone holds every toast's time: what a test looks at stays. The runtime has them once it has measured one.
    private static async Task Hold(IPage page)
    {
        await Until(page, "document.querySelector('[data-slot=toast]')?.style.getPropertyValue('--toast-height')");
        await page.EvaluateAsync("() => dispatchEvent(new Event('blur'))");
    }

    private static Task Until(IPage page, string holds) => page.WaitForFunctionAsync($"() => Boolean({holds})");

    private static string Js(float number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
