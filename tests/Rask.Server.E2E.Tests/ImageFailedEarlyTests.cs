using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>An image the browser gave up on before the page's script was there still runs its <c>OnError</c>, once.</summary>
public sealed class ImageFailedEarlyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task An_image_that_failed_before_the_page_was_live_runs_its_OnError_once()
    {
        // The script is let through only after the image has failed.
        await using var session = await HookSession.OpenAsync<EarlyImagePage>(playwright, journey: nameof(ImageFailedEarlyTests), beforeLoad: async page =>
        {
            await page.AddInitScriptAsync("addEventListener('error', e => { if (e.target instanceof HTMLImageElement) window.__failed = true; }, true)");
            await page.RouteAsync("**/rask/rask.js*", async route =>
            {
                await page.WaitForFunctionAsync("() => window.__failed === true");
                await route.ContinueAsync();
            });
        });

        await Expect(session.Page.Locator("#said")).ToHaveTextAsync("failed 1");
        await session.Page.ClickAsync("#again");
        await Expect(session.Page.Locator("#drawn")).ToHaveTextAsync("1");

        Assert.Equal("failed 1", await session.Page.TextContentAsync("#said"));
    }
}

/// <summary>An image whose bytes are no picture.</summary>
public sealed partial class EarlyImagePage : Component
{
    private int _failed;
    private int _drawn;

    protected override Component? HeadAssets => Markup.Title["an image that is none"];

    protected override Component? Render() =>
        Div[
            Img.Src("data:image/gif;base64,AAAA").Alt("").OnError(() => _failed++),
            P.Id("said")["failed " + _failed],
            Button.Id("again").OnClick(() => _drawn++)["Draw again"],
            P.Id("drawn")[_drawn.ToString(System.Globalization.CultureInfo.InvariantCulture)]
        ];
}
