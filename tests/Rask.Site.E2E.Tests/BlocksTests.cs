using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The page of blocks: previews in frames at three widths, their files to copy, and an app started only in the frame the reader goes to work in.</summary>
public sealed class BlocksTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    protected override ServiceWorkerPolicy ServiceWorkers => ServiceWorkerPolicy.Block;

    // The page's own app starts in the background, as every page's does; a preview's is another matter.
    private static bool IsAPreviewsRuntime(IRequest request) =>
        request.Url.Contains("/_framework/dotnet.native.", StringComparison.Ordinal) && request.Frame.ParentFrame is not null;

    [Fact]
    public Task A_block_is_looked_at_at_three_widths_copied_and_tried() => RunAsync(async () =>
    {
        var started = new HashSet<string>(StringComparer.Ordinal);
        Page.Request += (_, request) =>
        {
            if (IsAPreviewsRuntime(request))
            {
                lock (started)
                {
                    started.Add(new Uri(request.Frame.Url).AbsolutePath);
                }
            }
        };
        await Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await Page.SetViewportSizeAsync(1440, 900);
        await Page.GotoAsync("/blocks/login/");
        await WaitForInteractiveAsync();
        var block = Page.Locator("#login-04");
        var frame = block.Locator("iframe");

        await StepAsync("the frame is as wide as the page, a tablet or a phone", async () =>
        {
            foreach (var (name, width) in new[] { ("Tablet", 768), ("Mobile", 390) })
            {
                await block.GetByTitle(name).ClickAsync();
                await Expect(frame).ToHaveCSSAsync("width", $"{width}px");
            }

            await block.GetByTitle("Desktop").ClickAsync();
            await Page.WaitForFunctionAsync("() => document.querySelector('#login-04 iframe').getBoundingClientRect().width > 1000");
        });

        await StepAsync("its files stand beside each other, and one is copied as it is shown", async () =>
        {
            await block.GetByRole(AriaRole.Tab, new() { Name = "Code", Exact = true }).ClickAsync();
            await block.GetByRole(AriaRole.Tab, new() { Name = "LoginForm.cs" }).ClickAsync();
            await block.Locator("[data-rask-copy]:visible").ClickAsync();
            await Page.WaitForFunctionAsync("async () => (await navigator.clipboard.readText()).startsWith('public sealed partial class LoginForm : Component')");
        });

        await StepAsync("no app has started; a press in the frame starts that one's and no other's", async () =>
        {
            await block.GetByRole(AriaRole.Tab, new() { Name = "Preview" }).ClickAsync();
            await Expect(block.FrameLocator("iframe").GetByLabel("Email")).ToBeVisibleAsync();
            Assert.Empty(started);

            await block.FrameLocator("iframe").GetByLabel("Email").ClickAsync();
            await Expect(block.FrameLocator("iframe").Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0, new() { Timeout = 60_000 });
            Assert.Equal(["/blocks/view/login-04/"], started);
        });
    });

    [Fact]
    public Task A_resting_preview_starts_by_a_press_or_the_keys_and_not_as_the_page_is_scrolled() => RunAsync(async () =>
    {
        var started = 0;
        Page.Request += (_, request) => started += IsAPreviewsRuntime(request) ? 1 : 0;
        await Page.SetViewportSizeAsync(1440, 900);
        await Page.GotoAsync("/blocks/sidebar/");
        await WaitForInteractiveAsync();
        var block = Page.Locator("#sidebar-07");
        var inside = block.FrameLocator("iframe");
        await block.ScrollIntoViewIfNeededAsync();

        await StepAsync("the wheel passes over it", async () =>
        {
            await Expect(inside.Locator("[data-slot=sidebar]").First).ToHaveAttributeAsync("data-state", "expanded");
            var box = (await block.Locator("iframe").BoundingBoxAsync())!;
            await Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
            await Page.Mouse.WheelAsync(0, 40);
            await Expect(inside.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);
            Assert.Equal(0, started);
        });

        await StepAsync("the first press folds its sidebar, and it stays folded as the app takes over", async () =>
        {
            await inside.Locator("[data-slot=sidebar-trigger]").First.ClickAsync();
            await Expect(inside.Locator("[data-slot=sidebar]").First).ToHaveAttributeAsync("data-state", "collapsed");
            await Expect(inside.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0, new() { Timeout = 60_000 });
            await Expect(inside.Locator("[data-slot=sidebar]").First).ToHaveAttributeAsync("data-state", "collapsed");
            Assert.NotEqual(0, started);
        });

        await StepAsync("a key pressed in it starts another", async () =>
        {
            var other = Page.Locator("#sidebar-03");
            await other.ScrollIntoViewIfNeededAsync();
            await other.FrameLocator("iframe").Locator("[data-slot=sidebar-trigger]").First.PressAsync("Tab");
            await Expect(other.FrameLocator("iframe").Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0, new() { Timeout = 60_000 });
        });
    });

    [Theory]
    [InlineData("sidebar-07", "left")]
    [InlineData("sidebar-14", "right")]
    public Task A_sidebar_lies_on_its_own_side_on_a_desk_and_on_a_phone(string block, string side) => RunAsync(async () =>
    {
        foreach (var width in new[] { 1280, 390 })
        {
            await Page.SetViewportSizeAsync(width, 800);
            await Page.GotoAsync($"/blocks/view/{block}/");
            await WaitForInteractiveAsync();
            if (width == 390)
            {
                await Page.Locator("[data-slot=sidebar-trigger]").ClickAsync();
            }

            var panel = Page.Locator("[data-slot=sidebar-container]");
            await Expect(panel).ToBeVisibleAsync();
            await Page.WaitForFunctionAsync(
                "([side]) => { const box = document.querySelector('[data-slot=sidebar-container]').getBoundingClientRect(); return box.width > 200 && box.width < innerWidth && Math.abs(side === 'left' ? box.left : innerWidth - box.right) < 1; }",
                new[] { side });
        }
    });

    [Fact]
    public Task A_form_pressed_before_the_app_is_up_is_not_sent_by_the_browser() => RunAsync(async () =>
    {
        // The runtime never comes: what the page does in the meantime is all there is.
        await Page.RouteAsync("**/_framework/dotnet.*", static _ => Task.CompletedTask);
        var loads = new List<string>();
        await Page.GotoAsync("/blocks/view/login-01/");
        Page.Request += (_, request) =>
        {
            if (request.IsNavigationRequest)
            {
                loads.Add(request.Url);
            }
        };
        await Page.GetByLabel("Email").EvaluateAsync("field => field.value = 'm@example.com'");
        await Page.GetByLabel("Password").EvaluateAsync("field => field.value = 'typed'");

        // Sent, it would be a load of this address with what was typed in it.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Login", Exact = true }).ClickAsync();
        await Page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => setTimeout(done)))");

        Assert.Empty(loads);
        Assert.Equal("", new Uri(Page.Url).Query);
    });
}
