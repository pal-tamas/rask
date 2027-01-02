using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     shadcn's area chart example over the socket: the drawing follows its container's size, one frame for each change of the box, and a chart
///     that is hidden keeps its drawing until it is shown again.
/// </summary>
public sealed class UiChartBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string ViewBox = "() => document.querySelector('[data-slot=chart] svg').getAttribute('viewBox')";

    [Fact]
    public async Task A_chart_is_drawn_for_the_box_the_browser_measured_and_again_for_each_new_box_with_one_frame_each()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(UiChartBrowserTests), new() { ViewportSize = new() { Width = 1000, Height = 900 } });
        var page = journey.Page;
        var sent = 0;
        page.WebSocket += (_, socket) => socket.FrameSent += (_, _) => Interlocked.Increment(ref sent);
        await page.GotoAsync(app.BaseUrl + "/view/chart-area-default");

        await journey.StepAsync("it is drawn for the box the browser measured, in the box's own units", async () =>
        {
            await page.WaitForFunctionAsync("() => { const c = document.querySelector('[data-slot=chart]'); return c?.querySelector('svg')?.getAttribute('viewBox')?.startsWith('0 0 ' + c.getBoundingClientRect().width + ' ') }");
            var widths = await page.EvaluateAsync<double[]>("() => { const c = document.querySelector('[data-slot=chart]'); return [c.getBoundingClientRect().width, c.querySelector('svg').getBoundingClientRect().width]; }");

            Assert.Equal(widths[0], widths[1]);
        });

        await journey.StepAsync("a new width draws it again, and the browser says so in one frame", async () =>
        {
            await page.WaitForTimeoutAsync(300);
            var before = Volatile.Read(ref sent);
            await page.EvaluateAsync("() => { document.querySelector('[data-slot=chart]').style.width = '300px'; }");
            await page.WaitForFunctionAsync("() => document.querySelector('[data-slot=chart] svg')?.getAttribute('viewBox')?.startsWith('0 0 300 ')");
            await page.WaitForTimeoutAsync(300);

            Assert.Equal(1, Volatile.Read(ref sent) - before);
        });

        await journey.StepAsync("hidden, it keeps its drawing, and shown again it is drawn for the box it has then", async () =>
        {
            await page.EvaluateAsync("() => { const c = document.querySelector('[data-slot=chart]'); c.style.display = 'none'; c.style.width = '240px'; }");
            await page.WaitForTimeoutAsync(400);
            var whileHidden = await page.EvaluateAsync<string>(ViewBox);
            await page.EvaluateAsync("() => { document.querySelector('[data-slot=chart]').style.display = ''; }");
            await page.WaitForFunctionAsync("() => document.querySelector('[data-slot=chart] svg')?.getAttribute('viewBox')?.startsWith('0 0 240 ')");

            Assert.StartsWith("0 0 300 ", whileHidden, StringComparison.Ordinal);
        });
    }
}
