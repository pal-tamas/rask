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
            return "installed";
        })()
        """;

    private static readonly (string Slug, string Heading)[] Pages =
        [("checkbox", "Checkbox"), ("radio-group", "Radio"), ("switch", "Switch"), ("select", "Select"), ("table", "Table")];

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

        // The page's own context: the browser the fixture shares runs other tests' pages at the same time, each with a
        // worker of its own for this same origin, and Target.getTargets lists every one of them. Taking the first
        // instrumented another test's worker, and this page's runtime was answered by one nobody held (CI run
        // 50002759563, Linux, where the suite runs in parallel).
        var browser = await Page.Context.Browser!.NewBrowserCDPSessionAsync();
        var page = await Page.Context.NewCDPSessionAsync(Page);
        var context = (await page.SendAsync("Target.getTargetInfo"))!.Value.GetProperty("targetInfo").GetProperty("browserContextId").GetString()!;
        await page.SendAsync("ServiceWorker.enable");
        var worker = new Worker(browser);

        foreach (var (slug, heading) in Pages)
        {
            // The last page's worker was ended; a request starts the next one, which is the one to instrument. Each
            // step waits for the worker's own answer before the next, so the hold is in place before the page asks.
            await Page.EvaluateAsync("() => fetch('/icon.svg').then(r => r.text())");
            await worker.AttachAsync(context);
            await worker.SendAsync("Runtime.enable", new { });
            var installed = await worker.SendAsync("Runtime.evaluate", new { expression = HoldAfterTheRuntimeIsAnswered });
            Assert.Equal("installed", installed.GetProperty("result").GetProperty("value").GetString());

            await Page.GotoAsync($"{UiTab}/{slug}/", new PageGotoOptions { WaitUntil = WaitUntilState.Commit });
            await worker.Held;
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

    // This page's service worker, spoken to through the browser's session: each command answered by its id, and the
    // hold's word heard from this worker alone.
    private sealed class Worker
    {
        private readonly ICDPSession _browser;
        private readonly Dictionary<int, TaskCompletionSource<JsonElement>> _answers = [];
        private readonly Lock _lock = new();
        private TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string? _session;
        private int _id;

        public Worker(ICDPSession browser)
        {
            _browser = browser;
            browser.Event("Target.receivedMessageFromTarget").OnEvent += (_, e) =>
            {
                if (e!.Value.GetProperty("sessionId").GetString() != Volatile.Read(ref _session))
                {
                    return;
                }

                var text = e.Value.GetProperty("message").GetString()!;
                using var message = JsonDocument.Parse(text);
                if (message.RootElement.TryGetProperty("id", out var id))
                {
                    TaskCompletionSource<JsonElement>? answer;
                    lock (_lock)
                    {
                        _answers.Remove(id.GetInt32(), out answer);
                    }

                    answer?.TrySetResult(message.RootElement.TryGetProperty("result", out var result)
                        ? result.Clone()
                        : throw new InvalidOperationException("The worker refused a command: " + text));
                }
                else if (text.Contains("rask-e2e-held", StringComparison.Ordinal))
                {
                    _held.TrySetResult();
                }
            };
        }

        // Signalled once the worker has answered the runtime's request and its thread is held.
        public Task Held => _held.Task;

        // The one service worker running in the page's browser context.
        public async Task AttachAsync(string context)
        {
            var targets = await _browser.SendAsync("Target.getTargets");
            var ours = targets!.Value.GetProperty("targetInfos").EnumerateArray()
                // A worker the browser lists without a context (seen on Linux CI) is no page's of this test.
                .Where(target => target.GetProperty("type").GetString() == "service_worker"
                                 && target.TryGetProperty("browserContextId", out var owner)
                                 && owner.GetString() == context)
                .Select(target => target.GetProperty("targetId").GetString()!)
                .ToList();
            Assert.True(ours.Count == 1, $"The page's context runs {ours.Count} service workers, not one.");
            var attached = await _browser.SendAsync("Target.attachToTarget", new Dictionary<string, object>
            {
                ["targetId"] = ours[0],
                ["flatten"] = false,
            });
            _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _session, attached!.Value.GetProperty("sessionId").GetString()!);
        }

        // Sends a command to the worker and returns its answer.
        public async Task<JsonElement> SendAsync(string method, object parameters)
        {
            var answer = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            int id;
            lock (_lock)
            {
                id = ++_id;
                _answers[id] = answer;
            }

            await _browser.SendAsync("Target.sendMessageToTarget", new Dictionary<string, object>
            {
                ["sessionId"] = _session!,
                ["message"] = JsonSerializer.Serialize(new { id, method, @params = parameters }),
            });
            return await answer.Task;
        }
    }
}
