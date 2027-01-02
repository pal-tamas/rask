using System.Net;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Endpoints;

/// <summary>
///     A reader's browser has its page after a second, whatever it still reads, and the rest follows. What only reads the answer waits for
///     all of it, its status and its title too.
/// </summary>
public sealed class FirstAnswerTests
{
    private static readonly TimeSpan Whole = TimeSpan.FromMinutes(5);

    [Theory]
    [InlineData("found", "Crate found | App")]
    [InlineData("missing", "Page not found")]
    public async Task A_browser_has_the_page_while_it_is_read_and_hears_the_rest(string crate, string rest)
    {
        var read = FirstAnswerCrate.Held();
        using var host = Host();

        using var answer = await host.Http.SendAsync(Navigation("/first-answer/" + crate), TestContext.Current.CancellationToken);
        var served = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var sessionId = MarkupAssert.SessionId(served);
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, TestContext.Current.CancellationToken);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        read.SetResult();

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("is being read", served, StringComparison.Ordinal);
        Assert.Contains(rest, await ws.ReceiveUntilAsync(frame => frame.Contains(rest, StringComparison.Ordinal), rest), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("found", HttpStatusCode.OK, "Crate found | App</title>")]
    [InlineData("missing", HttpStatusCode.NotFound, "Page not found")]
    [InlineData("moved", HttpStatusCode.Found, null)]
    public async Task What_hears_nothing_after_the_answer_waits_for_all_of_it(string crate, HttpStatusCode status, string? said)
    {
        var read = FirstAnswerCrate.Held();
        using var host = Host();

        var asked = host.Http.GetAsync("/first-answer/" + crate, TestContext.Current.CancellationToken);
        await Task.WhenAny(asked, Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken));
        var waited = !asked.IsCompleted;
        read.SetResult();
        using var answer = await asked;

        Assert.True(waited, "It was answered before the page was read.");
        Assert.Equal(status, answer.StatusCode);
        Assert.Contains(said ?? "", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(crate is "moved" ? "/first-answer/found" : null, answer.Headers.Location?.ToString());
    }

    [Fact]
    public async Task A_page_read_within_the_second_is_answered_whole()
    {
        FirstAnswerCrate.Held().SetResult();
        using var host = Host();

        using var answer = await host.Http.SendAsync(Navigation("/first-answer/missing"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    private static RaskTestHost Host() => RaskTestHost.Create<FirstAnswerApp>(configureServer: static o => o.QuiescenceTimeout = Whole);

    // As a browser asks for what fills a tab.
    private static HttpRequestMessage Navigation(string path) => new(HttpMethod.Get, path) { Headers = { { "Sec-Fetch-Mode", "navigate" }, { "Sec-Fetch-Dest", "document" } } };
}

public sealed partial class FirstAnswerApp(RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } title ? $"{title} | App" : "App"];

    protected override Component? Render() => Router;
}

[Route("/first-answer/{Crate}")]
public sealed partial class FirstAnswerCrate : Component
{
    private static TaskCompletionSource _read = new();

    private bool _isRead;

    public string Crate { get; set; } = "";

    protected override string? PageTitle => _isRead ? "Crate " + Crate : null;

    /// <summary>The next page is read once the test completes this.</summary>
    internal static TaskCompletionSource Held() => _read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task OnMount()
    {
        await _read.Task;
        switch (Crate)
        {
            case "missing":
                throw new NoCrate();
            case "moved":
                Routes.FirstAnswerCrate("found").Go();
                return;
            default:
                _isRead = true;
                return;
        }
    }

    protected override Component? Render() => _isRead ? H1.Id("crate")[Crate] : P["The crate is being read"];

    private sealed class NoCrate : NotFound
    {
        public override string Sentence => "There is no such crate.";
    }
}
