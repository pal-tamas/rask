using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask.Server.Tests.Infrastructure;

internal sealed class RaskTestHost : IDisposable
{
    private readonly WebApplication _app;

    private readonly string _pathBase;

    // The stop, once it is asked for: a test's own, or the dispose's.
    private Task? _stop;

    private RaskTestHost(WebApplication app, TestServer server, string pathBase)
    {
        _pathBase = pathBase;
        _app = app;
        Server = server;
        Http = server.CreateClient();
        WebSockets = server.CreateWebSocketClient();
        Store = server.Services.GetRequiredService<LiveSessionStore>();
    }

    public TestServer Server { get; }
    public HttpClient Http { get; }
    public WebSocketClient WebSockets { get; }
    public LiveSessionStore Store { get; }

    public IServiceProvider Services => Server.Services;

    public Uri WebSocketUri => new(new Uri(Server.BaseAddress, _pathBase + "/rask/ws").ToString().Replace("http://", "ws://"));

    /// <summary>
    ///     Stops the host the way a SIGTERM does — fires <c>ApplicationStopping</c>, then awaits every
    ///     hosted service's <c>StopAsync</c>. Lets a test observe the shutdown drain (and assert on what
    ///     is true *when the stop returns*) instead of disposing and losing the host.
    /// </summary>
    public Task StopAsync() => _stop ??= _app.StopAsync();

    public void Dispose()
    {
        Http.Dispose();

        // Stopped before it is disposed, as every real host is (RunAsync stops, then disposes): disposed unstopped, the
        // container disposed what a background loop was still using while that loop ran, and the loop's next step failed
        // on it — a poll, a handler, a log line — or did not, as the threads fell.
        StopAsync().GetAwaiter().GetResult();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    ///     The document as an app mounted beside another has it (the console, the devtools' panel): no toast to say a fault in, so the page is replaced.
    /// </summary>
    public static void WithoutToasts(IServiceCollection services) => services.RemoveAll<RaskDocumentDefaults>();

    public static RaskTestHost Create<TApp>(
        Action<IServiceCollection>? configureServices = null,
        Action<IApplicationBuilder>? configureMiddleware = null,
        string pathBase = "",
        Action<RaskServerOptions>? configureServer = null,
        LiveDiffMode diffMode = LiveDiffMode.Auto,
        string? environment = null,
        Action<RaskCultureOptions>? configureCulture = null,
        bool endpointRouting = false,
        Rask.Values.Culture? culture = null,
        string? timeZone = "Etc/UTC")
        where TApp : Component
    {
        // Defaults to whatever WebApplication picks (Production under test, absent an env var).
        // Pass `environment` to exercise the Development-gated dev-time behaviour.
        var builder = environment is null
            ? WebApplication.CreateBuilder()
            : WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        // The test's flow reaches the host's work — its requests, its sockets and the sessions they open — as a test's own
        // in-memory render does: what the test captures or isolates for itself (RaskDiagnostics.Capture, RouteTable.Isolate)
        // is its host's too, and never another test's.
        builder.WebHost.UseTestServer(static o => o.PreserveExecutionContext = true);
        builder.Services.AddRouting();
        // Per-host WS / grace-period limits (RaskServerLimits) AND the wire-payload shape (DiffMode,
        // carried on the LiveSessionStore) are seeded here, so each TestServer carries its own — tests
        // that assert on a specific diff/full payload pass diffMode instead of writing a process-global
        // static, which lets them run in parallel.
        builder.AddRask(
            configure: live => live.DiffMode = diffMode,
            // A TEST does not inherit the production shutdown budget. RaskServerOptions.ShutdownDrainTimeout
            // defaults to 5 SECONDS, which is right for a real server draining real sessions and pure cost
            // here: every test that calls StopAsync() without an opinion about the budget paid it in full.
            // Five tests in ShutdownDrainTests did exactly that at ~7s each (5s drain + a 2s receive), which
            // was 35s of the 65s this assembly took — the single longest pole in the whole unit gate.
            //
            // Applied BEFORE the caller's own configureServer, so a test that DOES have an opinion still
            // wins: the ones asserting the budget set 200ms or Zero explicitly and are unaffected. Nothing
            // asserts the default through this host — the options tests construct RaskServerOptions directly.
            configureServer: o =>
            {
                o.ShutdownDrainTimeout = TimeSpan.FromMilliseconds(200);
                configureServer?.Invoke(o);
            },
            configureCulture: configureCulture,
            culture: culture,
            // Named, as a CI runner's: an app that lists "en" first would otherwise ask for one (its home region, US,
            // keeps several), and one that lists "hu" would move every page beside it onto Budapest's wall clock.
            timeZone: timeZone);
        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        app.UseRouting();
        app.UseWebSockets();
        configureMiddleware?.Invoke(app);
        // The endpoint-routing overload is what a host that composes its own pipeline calls: no WebApplication.
        if (endpointRouting)
            ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app).MapRask<TApp>(pathBase: pathBase);
        else
            app.MapRask<TApp>(pathBase: pathBase);

        app.StartAsync().GetAwaiter().GetResult();

        var server = app.GetTestServer();
        return new RaskTestHost(app, server, pathBase);
    }
}
