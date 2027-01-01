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

    [Fact]
    public Task A_block_is_looked_at_at_three_widths_copied_and_tried() => RunAsync(async () =>
    {
        var started = new HashSet<string>(StringComparer.Ordinal);
        Page.Request += (_, request) =>
        {
            if (request.Url.Contains("/_framework/dotnet.native.", StringComparison.Ordinal))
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
}
