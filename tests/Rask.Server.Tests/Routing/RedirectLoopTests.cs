using System.Collections.Concurrent;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Routing;

// Two pages that each send the reader to the other. The server follows a redirect ten times and no further: the
// next page to navigate is told so by an exception, the reader is left on it, and the session goes on.
[Collection("DiagnosticsSink")]
public sealed class RedirectLoopTests
{
    [Fact]
    public async Task A_link_into_two_pages_that_redirect_to_each_other_ends_with_an_error_and_the_session_goes_on()
    {
        // Before the session opens: its socket's work carries this flow's capture.
        using var reported = new CapturedDiagnostics();
        await using var redirects = await RedirectingSession.Open("/redirect/start", LiveDiffMode.DisabledFull);

        var looped = await redirects.Navigate("/redirect/ping");
        var after = await redirects.Navigate("/redirect/start");

        var stopped = Assert.Single(looped, f => LiveFrames.HistoryUrl(f) is not null);
        Assert.Matches("^/redirect/p[io]ng$", LiveFrames.HistoryUrl(stopped));
        Assert.Contains(reported.Errors, e => e.StartsWith("Too many redirects", StringComparison.Ordinal));
        Assert.Contains(after, f => f.Contains("start-content", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_handler_that_goes_into_a_redirect_loop_ends_with_an_error_and_does_not_hang()
    {
        // Before the session opens: its socket's work carries this flow's capture.
        using var reported = new CapturedDiagnostics();
        await using var redirects = await RedirectingSession.Open("/redirect/start", LiveDiffMode.DisabledFull);

        var frames = await redirects.Click("to-ping");

        var stopped = Assert.Single(frames, f => LiveFrames.HistoryUrl(f) is not null);
        Assert.Matches("^/redirect/p[io]ng$", LiveFrames.HistoryUrl(stopped));
        Assert.Contains(reported.Errors, e => e.StartsWith("Too many redirects", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_pages_that_each_load_and_then_redirect_to_the_other_are_stopped_with_an_error_the_reader_sees()
    {
        await using var redirects = await RedirectingSession.Open("/redirect/start", LiveDiffMode.DisabledFull);

        await redirects.Send(new { type = "navigate", path = "/redirect/slow-ping", query = "" });
        var hops = new List<string>();
        while (hops.Count == 0 || !hops[^1].Contains("rask-error-boundary", StringComparison.Ordinal))
        {
            hops.Add(await redirects.Ws.ReceiveTextAsync());
        }

        var after = await redirects.Ws.SettledAsync();

        // Each page is shown as it is reached and the next one replaces it, so the loop costs the reader one
        // history entry. The reader is told that it failed, never why: the sentence is the log's.
        Assert.Single(hops, static f => LiveFrames.HistoryUrl(f) is not null && f.Contains("\"push\"", StringComparison.Ordinal));
        Assert.All(
            hops.Where(static f => LiveFrames.HistoryUrl(f) is not null),
            static f => Assert.Matches("^/redirect/slow-p[io]ng$", LiveFrames.HistoryUrl(f)));
        Assert.DoesNotContain("Too many redirects", hops[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(after, f => LiveFrames.HistoryUrl(f) is not null);
    }

    // The test's own capture of what the framework reports, for the life of one test.
    private sealed class CapturedDiagnostics : IDisposable
    {
        private readonly ConcurrentQueue<RaskDiagnosticEvent> _events = new();
        private readonly IDisposable _capture;

        public CapturedDiagnostics() => _capture = RaskDiagnostics.Capture(_events.Enqueue);

        public IEnumerable<string> Errors => _events.Select(e => e.Exception?.Message ?? string.Empty);

        public void Dispose() => _capture.Dispose();
    }
}
