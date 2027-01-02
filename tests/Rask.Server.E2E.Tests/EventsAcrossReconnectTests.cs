using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A click sent into a connection at the moment it dies: the browser sends it again on the next connection, and it
///     runs once — whether the server never read it, or read it and its answer was what got lost (#1258).
/// </summary>
/// <remarks>
///     One journey per transport (the socket, the HTTP stream), each with a step for a click the server never read and
///     one for a click whose answer was what got lost, on a page loaded afresh for each.
///     <para>
///         The death is staged between the page and the server: the frame that carries the click is held back, or let
///         through, and the page's end of the connection is cut at once, so no ack can come back on it.
///     </para>
/// </remarks>
public sealed class EventsAcrossReconnectTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Settled = new() { Timeout = 20_000 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_click_sent_as_its_connection_dies_arrives_once(bool overHttp)
    {
        await using var host = await LiveServerHost.StartAsync<CounterPage>(blockWebSockets: overHttp);
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(EventsAcrossReconnectTests) + (overHttp ? "-http" : "-socket"));
        var page = journey.Page;
        var cut = 0;
        var reachedTheServer = false;
        if (overHttp)
        {
            await page.RouteAsync(new Regex("/_rask/send(/|$)"), async route =>
            {
                if (route.Request.PostData?.Contains("\"seq\"", StringComparison.Ordinal) == true
                    && Interlocked.Exchange(ref cut, 1) == 0)
                {
                    if (Volatile.Read(ref reachedTheServer))
                    {
                        await route.FetchAsync();
                    }

                    await route.AbortAsync();
                    return;
                }

                await route.ContinueAsync();
            });
        }
        else
        {
            await page.RouteWebSocketAsync(new Regex("/rask/ws"), socket =>
            {
                var server = socket.ConnectToServer();
                socket.OnMessage(frame =>
                {
                    var text = frame.Text!;
                    var dies = text.Contains("\"seq\"", StringComparison.Ordinal) && Interlocked.Exchange(ref cut, 1) == 0;
                    if (!dies || Volatile.Read(ref reachedTheServer))
                    {
                        server.Send(text);
                    }

                    if (dies)
                    {
                        _ = socket.CloseAsync();
                    }
                });
                server.OnMessage(frame =>
                {
                    try
                    {
                        socket.Send(frame.Text!);
                    }
                    catch (PlaywrightException)
                    {
                        // The page's end is cut: what the server answered on this connection is lost, as in a real drop.
                    }
                });
            });
        }

        foreach (var reached in new[] { false, true })
        {
            var step = reached
                ? "a click the server read before its answer was lost runs once"
                : "a click the server never read is sent again on the next connection and runs once";
            await journey.StepAsync(step, async () =>
            {
                // A fresh page, whose first click is the one sent into the dying connection.
                Volatile.Write(ref reachedTheServer, reached);
                Volatile.Write(ref cut, 0);
                await page.GotoAsync(host.BaseUrl + "/");
                await page.WaitForFunctionAsync("() => document.body.inert === false");
                await page.ClickAsync("#bump");
                await Expect(page.Locator("#count")).ToHaveTextAsync("count=1", Settled);
                await page.WaitForFunctionAsync("() => document.body.inert === false");

                await page.ClickAsync("#bump");

                // Had the click run twice, the next one would read three.
                await Expect(page.Locator("#count")).ToHaveTextAsync("count=2", Settled);
                Assert.Equal(1, Volatile.Read(ref cut));
            });
        }
    }
}
