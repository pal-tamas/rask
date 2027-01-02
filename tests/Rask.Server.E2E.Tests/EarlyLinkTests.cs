using System.Collections.Concurrent;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Components;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A link of the app pressed before the page is live. On a published page: <c>RuntimeArrivalTests</c> of the site.</summary>
public sealed partial class EarlyLinkTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Before_the_script_is_there_the_browser_follows_it()
    {
        await using var host = await LiveServerHost.StartAsync<LinkApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync();
        var comes = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await page.RouteAsync("**/rask/rask.js*", async route =>
        {
            await comes.Task;
            await route.ContinueAsync();
        });
        await page.GotoAsync(host.BaseUrl + "/back/plain", new() { WaitUntil = WaitUntilState.Commit });

        await page.Locator("#to-short").ClickAsync();

        await Expect(page.Locator("#rows")).ToHaveAttributeAsync("data-kind", "short");
        Assert.EndsWith("/back/short", page.Url, StringComparison.Ordinal);
        comes.SetResult();
        await page.CloseAsync();
    }

    // The script has taken the press and the server has answered nothing yet: it is kept, and followed as soon as the page is live.
    [Fact]
    public async Task Before_the_page_is_live_it_is_kept_and_followed_then()
    {
        await using var host = await LiveServerHost.StartAsync<LinkApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync();
        var held = new ConcurrentQueue<Action>();
        var holds = true;
        await page.RouteWebSocketAsync(new System.Text.RegularExpressions.Regex(".*"), socket =>
        {
            var server = socket.ConnectToServer();
            server.OnMessage(frame =>
            {
                void Send()
                {
                    if (frame.Text is { } text)
                    {
                        socket.Send(text);
                    }
                    else
                    {
                        socket.Send(frame.Binary!);
                    }
                }

                if (Volatile.Read(ref holds))
                {
                    held.Enqueue(Send);
                }
                else
                {
                    Send();
                }
            });
        });
        await page.GotoAsync(host.BaseUrl + "/back/plain");

        await page.Locator("#to-short").ClickAsync();
        await Expect(page.Locator("#rows")).ToHaveAttributeAsync("data-kind", "plain");
        Volatile.Write(ref holds, false);
        while (held.TryDequeue(out var send))
        {
            send();
        }

        await Expect(page.Locator("#rows")).ToHaveAttributeAsync("data-kind", "short");
        await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/back/short$"));
        await page.CloseAsync();
    }

    private sealed partial class LinkApp : Component
    {
        protected override Component? Render() => Router;
    }
}
