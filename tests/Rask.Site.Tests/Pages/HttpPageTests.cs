using System.Net;
using System.Text;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Pages;

using static Rask.Markup;

/// <remarks>
///     The retry tests run the demo on a <see cref="ManualClock" /> and move it forward themselves, instead of
///     sleeping through the loop's real 150 ms delays and 5 s deadlines. That makes a fetch that never settles
///     testable at all: four deadlines would otherwise be 20 s of wall clock. The persistent-failure test's old
///     6 s timeouts (#1067) were not slowness. The demo's last continuation called StateHasChanged while a poll
///     was mid-render, that render cleared the flag after reading the old state, and the page replayed its
///     placeholder from then on. <c>RenderSkipTests</c> pins the fix in Rask.Core.
/// </remarks>
public sealed partial class HttpPageTests : ComponentTest
{
    [Fact]
    public async Task Mounting_fetches_the_post_and_populates_the_article()
    {
        const string body =
            "{\"id\":1,\"title\":\"hello\",\"body\":\"the body text\"}";
        var (http, fakeHttp) = FakeHttp.WithJson(body);

        // Drive HttpFetchDemo directly through LiveHost — its standalone /http page was folded into
        // https://rask.sh/docs/guides/http-and-files/. Re-rendering the SAME host preserves the demo instance so the
        // awaited fetch's continuation result is observed.
        var page = Rendered.Render(() => HttpFetchDemo, Services(http, TimeProvider.System));
        await WaitFor.True(
            () => page.Render().Contains("the body text", StringComparison.Ordinal),
            TimeSpan.FromSeconds(5),
            "the fetched post never rendered");
        var html = page.Render();

        Assert.True(fakeHttp.RequestCount >= 1);
        // Verify the fetch went to the expected relative path, and the post rendered.
        Assert.Contains(fakeHttp.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/data/posts-1.json"));
        Assert.Contains("the body text", html);
    }

    [Fact]
    public async Task An_HTTP_failure_on_mount_takes_the_error_path()
    {
        // A genuine HTTP-status failure carries a StatusCode and must still surface the
        // error banner (the demo's error handling is a real feature).
        var (http, _) = FakeHttp.Throwing(
            new HttpRequestException("boom", null, HttpStatusCode.InternalServerError));

        var page = Rendered.Render(() => HttpFetchDemo, Services(http, TimeProvider.System));
        // Loading shows initially; after the fetch faults the error banner should appear on next render.
        await Task.Delay(120, TestContext.Current.CancellationToken);
        var html = page.Render();

        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_transient_transport_failure_on_mount_retries_and_loads()
    {
        // A fast browser refresh produces a transport-level HttpRequestException with no
        // StatusCode ("TypeError: Load failed") that can fire transiently on the surviving
        // page when its first fetch races the discarded page's network teardown. The page
        // must retry and self-heal rather than hang on the spinner — and must not flash the
        // error banner for a failure that recovers.
        const string body = "{\"id\":1,\"title\":\"hello\",\"body\":\"the body text\"}";
        var attempts = 0;
        var handler = new FakeHttp
        {
            Action = _ => Interlocked.Increment(ref attempts) <= 1
                ? throw new HttpRequestException("TypeError: Load failed")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                })
        };
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.local/") };
        var clock = new ManualClock(holdTimers: true);

        // The fetch + retry self-heal lives in HttpFetchDemo (the page just embeds its source).
        // Drive the demo directly through LiveHost so we assert on its rendered RESULT, not the
        // page's source-code pane (which contains the callout's own markup as literal text).
        var page = Rendered.Render(() => HttpFetchDemo, Services(http, clock));

        // The control: the first attempt failed inside the render and the loop is parked on its retry delay.
        Assert.Equal(1, attempts);
        Assert.Contains("Loading", page.Render(), StringComparison.Ordinal);

        // ONE step, past the 150 ms retry delay and short of the retry's own 5 s deadline, and then the clock
        // stands still. Moving it on every poll let a retry that was slow to land fall five polls behind, which
        // timed it out and sent a third request.
        clock.Advance(TimeSpan.FromSeconds(1));
        await WaitFor.True(
            () => page.Render().Contains("the body text", StringComparison.Ordinal),
            TimeSpan.FromSeconds(5),
            "the retried fetch never rendered its body");
        var html = page.Render();

        Assert.DoesNotContain("role=\"alert\"", html, StringComparison.Ordinal);
        Assert.Contains("the body text", html);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task A_persistent_transport_failure_on_mount_shows_the_error_after_retries()
    {
        // A transport failure that never recovers (every attempt throws a null-status
        // HttpRequestException) must surface the error banner once retries are exhausted —
        // never leave the page spinning forever.
        var (http, handler) = FakeHttp.Throwing(new HttpRequestException("TypeError: Load failed"));
        var clock = new ManualClock(holdTimers: true);

        var page = Rendered.Render(() => HttpFetchDemo, Services(http, clock));

        // The control. The first attempt fails inside the render, and the loop then parks on a retry delay
        // only this clock can end: however long the test waits here, nothing moves until it moves the clock.
        Assert.Equal(1, handler.RequestCount);
        Assert.Contains("Loading", page.Render(), StringComparison.Ordinal);
        Assert.Equal(1, handler.RequestCount);

        await WaitFor.True(
            () => AdvanceAndRender(page, clock).Contains("role=\"alert\"", StringComparison.Ordinal),
            TimeSpan.FromSeconds(6),
            "the exhausted retry loop never surfaced its error banner");
        var html = page.Render();

        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", html, StringComparison.Ordinal);
        // MaxTransientRetries + 1 attempts, then it stops.
        Assert.Equal(4, handler.RequestCount);
    }

    [Fact]
    public async Task A_fetch_on_mount_that_never_settles_times_out_after_retries()
    {
        // The failure the per-attempt deadline exists for: no exception, no response, an await that would
        // never return. Each attempt must give up on its own deadline and retry, and the last must say what
        // it was waiting for rather than "A task was canceled."
        var handler = new NeverSettles();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.local/") };
        var clock = new ManualClock(holdTimers: true);

        var page = Rendered.Render(() => HttpFetchDemo, Services(http, clock));
        await WaitFor.True(
            () => AdvanceAndRender(page, clock).Contains("role=\"alert\"", StringComparison.Ordinal),
            TimeSpan.FromSeconds(6),
            "four attempts that never settled never surfaced their timeout");
        var html = page.Render();

        Assert.Contains("The request did not complete within 5s.", html, StringComparison.Ordinal);
        Assert.Equal(4, handler.Attempts);
    }

    [Fact]
    public async Task An_HTTP_not_found_on_mount_surfaces_the_error_and_does_not_throw()
    {
        // A 404 carries a real StatusCode, so the demo surfaces the error banner (not a retry) and
        // never throws out of the lifecycle — the page/guide stays alive around it.
        var (http, _) = FakeHttp.WithStatus(HttpStatusCode.NotFound);

        var page = Rendered.Render(() => HttpFetchDemo, Services(http, TimeProvider.System));
        await Task.Delay(120, TestContext.Current.CancellationToken);
        var html = page.Render();

        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_guide_prerenders_the_post_from_the_sites_own_file_without_the_network()
    {
        // The default test services answer the demo's relative fetch from src/Rask.Site/wwwroot, as the
        // published site does. They used to hand it a client aimed at a host that does not exist, so every
        // unit test rendering this guide spent the retry delays waiting on DNS and still showed an error (#1108).
        var sp = TestServices.Default(routeState: TestRouteState.At("/docs/guides/http-and-files"));

#pragma warning disable RASK014 // the App is rendered directly as a root
        var result = await global::Rask.Core.Live.RaskPrerender.RenderDocument(
            new global::Rask.Site.App(), sp, TimeSpan.FromSeconds(10), cancellationToken: TestContext.Current.CancellationToken);
#pragma warning restore RASK014

        Assert.False(result.TimedOut, $"did not settle ({result.Waves} waves)");
        Assert.Contains("Components are just methods", result.Html, StringComparison.Ordinal);
        // The demo's own failure, a callout: a Flux field's message is role="alert" too, shown or not.
        Assert.DoesNotMatch("<[^>]*data-ui-callout[^>]*role=\"alert\"|<[^>]*role=\"alert\"[^>]*data-ui-callout", result.Html);
    }

    private static IServiceProvider Services(HttpClient http, TimeProvider time) =>
        LiveHost.Services((typeof(HttpClient), (object)http), (typeof(TimeProvider), (object)time));

    // One poll of a wait: move the clock a second, past any retry delay the loop has set and a fifth of the way
    // through an attempt's deadline, then look at what rendered. The loop sets its next timer on a thread-pool
    // turn, so one large advance up front would fire nothing it had not set yet.
    private static string AdvanceAndRender(Rendered page, ManualClock clock)
    {
        clock.Advance(TimeSpan.FromSeconds(1));
        return page.Render();
    }
}

// A fetch that neither responds nor fails: it settles only when its token is cancelled.
file sealed class NeverSettles : HttpMessageHandler
{
    public int Attempts;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Interlocked.Increment(ref Attempts);
        var never = new TaskCompletionSource<HttpResponseMessage>();
        ct.Register(() => never.TrySetCanceled(ct));
        return never.Task;
    }
}
