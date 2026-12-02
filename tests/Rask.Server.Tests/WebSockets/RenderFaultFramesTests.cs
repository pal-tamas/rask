using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.WebSockets;

// What the browser is SENT when a click makes the page throw as it renders, on a Production host: the error page with
// its reference, and no word of the exception or its cause.
[Collection("HostEnvironment")]
public sealed partial class RenderFaultFramesTests
{
    [Fact]
    public async Task A_render_that_throws_in_production_sends_the_error_page_with_no_word_of_the_exception()
    {
        using var host = RaskTestHost.Create<BreakingRenderApp>(diffMode: LiveDiffMode.DisabledFull, environment: "Production");
        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        var sessionId = MarkupAssert.SessionId(html);
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);

        await ws.SendJsonAsync(new { id = BreakHandler().Match(html).Groups[1].Value, type = "click" }, TestContext.Current.CancellationToken);
        var faulted = await ws.ReceiveUntilAsync(
            static frame => frame.Contains("rask-error-boundary", StringComparison.Ordinal), "the frame that draws the error page");

        var told = LiveFrames.Decoded(faulted);
        Assert.Matches("quote this reference: [A-Z0-9]+", told);
        Assert.DoesNotContain("hunter2", told, StringComparison.Ordinal);
        Assert.DoesNotContain("db.internal", told, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", told, StringComparison.Ordinal);
        Assert.DoesNotContain("TimeoutException", told, StringComparison.Ordinal);
        Assert.DoesNotContain("devError", told, StringComparison.Ordinal);
        Assert.Equal(WebSocketState.Open, ws.State);
    }

    [GeneratedRegex("<button id=\"break\"[^>]*data-rask-on-click=\"([^\"]+)\"", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex BreakHandler();
}
