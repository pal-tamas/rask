using System.Text.Json;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The browser may end a service worker whenever it likes, and a page the worker was answering must still boot.
///     The worker serves the .NET runtime's files from its cache; a body that streamed out through the worker was cut
///     when the worker ended, the page's import of <c>dotnet.runtime.js</c> failed with <c>net::ERR_ABORTED</c>, and
///     nothing retries an import — a prerendered page stayed on screen and never answered a click (CI run 49980611037).
/// </summary>
public sealed class ServiceWorkerEndWasmTests(WasmExampleAppFixture app, PlaywrightFixture pw) : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    // Instrumentation in the worker, not a change to it: once the worker has answered the runtime's request, its
    // thread is held, so a body still streaming out through it is open at the moment the browser ends the worker.
    private const string HoldAfterTheRuntimeIsAnswered = """
        (() => {
            const respondWith = FetchEvent.prototype.respondWith;
            FetchEvent.prototype.respondWith = function (answer) {
                respondWith.call(this, answer);
                if (this.request.url.includes("/_framework/dotnet.runtime.")) {
                    Promise.resolve(answer).then(() => {
                        console.log("rask-e2e-held");
                        const until = Date.now() + 3000;
                        while (Date.now() < until) {}
                    });
                }
            };
        })()
        """;

    private static readonly (string Slug, string Heading)[] Pages =
        [("checkbox", "Checkbox"), ("radio", "Radio"), ("switch", "Switch"), ("select", "Select"), ("table", "Table")];

    [Fact]
    public Task A_worker_ended_right_after_it_answers_the_runtime_does_not_stop_the_page_booting() => RunAsync(async () =>
    {
        var failed = new List<string>();
        Page.RequestFailed += (_, r) =>
        {
            if (r.Url.Contains("/_framework/", StringComparison.Ordinal))
            {
                lock (failed)
                {
                    failed.Add($"{r.Url} {r.Failure}");
                }
            }
        };

        // Two pages first, so the worker controls the page and holds the runtime in its cache.
        await OpenUiPageAsync("button", "Button");
        await OpenUiPageAsync("tabs", "Tabs");

        var browser = await Page.Context.Browser!.NewBrowserCDPSessionAsync();
        var page = await Page.Context.NewCDPSessionAsync(Page);
        await page.SendAsync("ServiceWorker.enable");
        var held = new TaskCompletionSource();
        browser.Event("Target.receivedMessageFromTarget").OnEvent += (_, e) =>
        {
            if (e!.Value.GetProperty("message").GetString()!.Contains("rask-e2e-held", StringComparison.Ordinal))
            {
                held.TrySetResult();
            }
        };
        var id = 0;

        foreach (var (slug, heading) in Pages)
        {
            // The last page's worker was ended; a request starts the next one, which is the one to instrument.
            await Page.EvaluateAsync("() => fetch('/icon.svg').then(r => r.text())");
            var worker = await AttachToTheWorkerAsync(browser);
            await SendToTheWorkerAsync(browser, worker, ++id, "Runtime.enable", new { });
            await SendToTheWorkerAsync(browser, worker, ++id, "Runtime.evaluate", new { expression = HoldAfterTheRuntimeIsAnswered });
            held = new TaskCompletionSource();

            await Page.GotoAsync($"{UiTab}/{slug}/", new PageGotoOptions { WaitUntil = WaitUntilState.Commit });
            await held.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await page.SendAsync("ServiceWorker.stopAllWorkers");

            await Expect(Page.Locator("main h1")).ToContainTextAsync(heading);
            await WaitForInteractiveAsync();
        }

        Assert.True(failed.Count == 0, "A runtime file was cut as the worker ended:\n" + string.Join('\n', failed));
    });

    /// <summary>
    ///     A prerendered page has no splash, so a boot that failed there said nothing: the page sat readable and dead.
    ///     The failure is told in a bar over the page.
    /// </summary>
    [Fact]
    public Task A_prerendered_page_whose_runtime_will_not_load_says_so() => RunAsync(async () =>
    {
        // On the context: a page's own route does not see the runtime's import here.
        await Page.Context.RouteAsync("**/_framework/dotnet.runtime.*.js", route => route.AbortAsync());
        await Page.GotoAsync($"{UiTab}/button/");
        await Expect(Page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);

        var bar = Page.Locator(".rask-boot-bar[data-rask-boot-error][role=alert]");
        await Expect(bar).ToBeVisibleAsync();
        await Expect(bar).ToContainTextAsync("This app failed to start.");
        await Expect(bar).ToContainTextAsync("dotnet.runtime");
        // The page stays readable under it.
        await Expect(Page.Locator("main h1")).ToContainTextAsync("Button");
    }, bootFailureIsTheSubject: true);

    private static async Task<string> AttachToTheWorkerAsync(ICDPSession browser)
    {
        var targets = await browser.SendAsync("Target.getTargets");
        foreach (var target in targets!.Value.GetProperty("targetInfos").EnumerateArray())
        {
            if (target.GetProperty("type").GetString() == "service_worker")
            {
                var attached = await browser.SendAsync("Target.attachToTarget", new Dictionary<string, object>
                {
                    ["targetId"] = target.GetProperty("targetId").GetString()!,
                    ["flatten"] = false,
                });
                return attached!.Value.GetProperty("sessionId").GetString()!;
            }
        }

        throw new InvalidOperationException("No service worker is running for the page.");
    }

    private static Task SendToTheWorkerAsync(ICDPSession browser, string worker, int id, string method, object parameters) =>
        browser.SendAsync("Target.sendMessageToTarget", new Dictionary<string, object>
        {
            ["sessionId"] = worker,
            ["message"] = JsonSerializer.Serialize(new { id, method, @params = parameters }),
        });
}
