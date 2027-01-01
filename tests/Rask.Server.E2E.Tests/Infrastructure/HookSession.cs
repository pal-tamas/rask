using System.Collections.Concurrent;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests.Infrastructure;

/// <summary>
///     One page of plain markup, served by a real Rask.Server app with the real <c>rask.js</c>, open in a browser.
/// </summary>
/// <remarks>
///     What the runtime-hook suites share. The hooks are keyed on attributes, so the page under test is the
///     attributes written out by hand: going through a kit component would prove the kit as well, which only
///     <c>UiDialogHookTests</c> sets out to do.
///     <para>
///         The session is a <see cref="Journey" /> (contributing/gates.md, "Browser journeys"): a host of its
///         own, a browser context of its own, and named steps (<see cref="StepAsync" />) that stop at the first one
///         that fails and keep its trace, screenshot, HTML and console under <c>TestResults/E2E/server/&lt;journey&gt;</c>.
///     </para>
///     <para>
///         An error the page did not catch fails the journey that raised it, whatever that journey was looking at:
///         closing the session throws with every one of them. A runtime that throws in a listener usually breaks
///         nothing a test would see, which is how one went unnoticed.
///     </para>
/// </remarks>
internal sealed class HookSession : IAsyncDisposable
{
    private readonly LiveServerHost _host;
    private readonly Journey _journey;
    private readonly ConcurrentQueue<string> _pageErrors;
    private bool _failed;

    private HookSession(LiveServerHost host, Journey journey, ConcurrentQueue<string> pageErrors)
    {
        _host = host;
        _journey = journey;
        _pageErrors = pageErrors;
        Page = journey.Page;
    }

    /// <summary>Every error the page has raised and not caught, oldest first.</summary>
    public IReadOnlyCollection<string> PageErrors => _pageErrors;

    public IPage Page { get; }

    public string BaseUrl => _host.BaseUrl;

    /// <summary>The app's services, for a step that checks what the server holds.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>How many WebSocket upgrades the browser has asked for.</summary>
    public int WebSocketAttempts => _host.WebSocketAttempts;

    /// <param name="playwright">The browser.</param>
    /// <param name="options">The context's options; a 1000 × 700 viewport when null.</param>
    /// <param name="beforeLoad">What to do to the page before it loads anything: an init script, a route.</param>
    /// <param name="path">The path the browser opens.</param>
    /// <param name="browser">A browser launched some other way than the fixture's — one that shows its scrollbars.</param>
    /// <param name="live">The app's live options: a suite that needs every render sent whole says so here.</param>
    /// <param name="cookieSignIn">Whether the app signs readers in with a cookie, so a page can be guarded.</param>
    /// <param name="pathBase">The prefix the app is mapped under; <paramref name="path" /> includes it.</param>
    /// <param name="beside">Maps what the host serves beside the app, outside its path base.</param>
    /// <param name="environment">The host's environment; whatever the process says when null.</param>
    /// <param name="endpointRouting">True to map the app through the endpoint-routing overload, as a host that composes its own pipeline does.</param>
    /// <param name="cultures">The languages the app ships; none when null.</param>
    /// <param name="server">The host's server options: a suite that needs its own navigation budget says so here.</param>
    /// <param name="services">What the app registers besides Rask: a query cache, a dispatcher.</param>
    /// <param name="blockWebSockets">True to refuse the socket, so the page runs over the HTTP stream.</param>
    /// <param name="journey">The journey's name: what its failure says and the folder its trace is kept in. The page's type name when null.</param>
    /// <param name="waitUntil">What the browser is waited for, for a page whose script is held back; its load when null.</param>
    public static async Task<HookSession> OpenAsync<TPage>(
        PlaywrightFixture playwright, BrowserNewContextOptions? options = null, Func<IPage, Task>? beforeLoad = null,
        string path = "/", IBrowser? browser = null, Action<Rask.Core.Live.RaskLiveOptions>? live = null,
        bool cookieSignIn = false, string pathBase = "", Action<Microsoft.AspNetCore.Builder.WebApplication>? beside = null,
        string? environment = null, bool endpointRouting = false, Action<RaskServerOptions>? server = null,
        Action<Rask.Core.Globalization.RaskCultureOptions>? cultures = null,
        Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? services = null,
        bool blockWebSockets = false, string? journey = null, WaitUntilState? waitUntil = null)
        where TPage : Component
    {
        var host = await LiveServerHost.StartAsync<TPage>(
            blockWebSockets: blockWebSockets, live: live, cookieSignIn: cookieSignIn, pathBase: pathBase, beside: beside,
            environment: environment, endpointRouting: endpointRouting, server: server, cultures: cultures, services: services);
        var walk = await Journey.StartAsync(
            browser ?? playwright.Browser, "server", journey ?? typeof(TPage).Name,
            options ?? new() { ViewportSize = new() { Width = 1000, Height = 700 } });
        var page = walk.Page;
        var pageErrors = new ConcurrentQueue<string>();
        page.PageError += (_, error) => pageErrors.Enqueue(error);
        await SlowMachine.ApplyAsync(page);
        if (beforeLoad is not null)
        {
            await beforeLoad(page);
        }

        await page.GotoAsync(host.BaseUrl + path, new() { WaitUntil = waitUntil });
        return new HookSession(host, walk, pageErrors);
    }

    /// <summary>
    ///     Runs one named step. A step that throws ends the journey there: its failure names the step and where its
    ///     trace was kept, and the steps after it do not run.
    /// </summary>
    public async Task StepAsync(string step, Func<Task> body)
    {
        try
        {
            await _journey.StepAsync(step, body);
        }
        catch (JourneyStepFailedException)
        {
            // The step's own failure is what the run reports: closing the session must not put the page errors it
            // left behind in its place.
            _failed = true;
            throw;
        }
    }

    /// <summary>
    ///     Loads the page again from nothing, for a step that needs it as drawn: the pointer moved off it and the
    ///     document left for a blank one first, so no hover, scroll position or typed value the browser would put
    ///     back on a reload carries over from the step before.
    /// </summary>
    public async Task LoadAgainAsync()
    {
        await Page.Mouse.MoveAsync(0, 0);
        await Page.GotoAsync("about:blank");
        await Page.GotoAsync(BaseUrl + "/");
    }

    /// <summary>How many times this page has asked the network for the behaviour hooks' bundle.</summary>
    public Task<int> HookBundleRequestsAsync() =>
        Page.EvaluateAsync<int>("() => performance.getEntriesByType('resource').filter(e => e.name.includes('/rask/rask-hooks.js')).length");

    /// <summary>Resolves once the behaviour hooks' bundle has run on this page.</summary>
    public Task HooksLoadedAsync() =>
        Page.WaitForFunctionAsync("() => performance.getEntriesByType('resource').some(e => e.name.includes('/rask/rask-hooks.js') && e.responseEnd > 0) && !window.__raskHookSeam.missed");

    /// <summary>Whether the element is a popover that is showing.</summary>
    public Task<bool> ShownAsync(string selector) =>
        Page.EvaluateAsync<bool>("s => document.querySelector(s).matches(':popover-open')", selector);

    /// <summary>The id of the element that has focus, or its tag name when it has none.</summary>
    public Task<string> FocusAsync() =>
        Page.EvaluateAsync<string>("() => document.activeElement.id || document.activeElement.tagName");

    /// <summary>Moves keyboard focus onto the element the way Tab does, so it is <c>:focus-visible</c>.</summary>
    public async Task TabToAsync(string selector)
    {
        await Page.EvaluateAsync("s => { const e = document.querySelector(s); const b = document.createElement('button'); b.id = '__before'; e.before(b); b.focus(); }", selector);
        await Page.Keyboard.PressAsync("Tab");
        await Page.EvaluateAsync("() => document.getElementById('__before').remove()");
    }

    public async ValueTask DisposeAsync()
    {
        await _journey.DisposeAsync();
        await _host.DisposeAsync();
        Assert.True(
            _failed || _pageErrors.IsEmpty,
            "The page raised an error nothing caught:" + Environment.NewLine + string.Join(Environment.NewLine, _pageErrors));
    }
}
