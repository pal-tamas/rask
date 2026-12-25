using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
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
        // Reset the static PathBase so a pathBase-configured host doesn't leak
        // into subsequent tests in the same AppDomain. Cheap; matches the
        // existing Diff-mode reset convention.
        LiveOptions.PathBase = string.Empty;
    }

    // The path base is the process's (LiveOptions.PathBase), and every page writes it into its runtime tag: a host
    // mounted under one, beside a test that reads its frames, adds 27 bytes to a frame of that other test's page and
    // makes it a frame of its own. So a test that mounts one runs alone, in a collection that never runs in parallel.
    private static void RunsAloneUnderAPathBase(string pathBase)
    {
        if (pathBase.Length == 0
            || TestContext.Current.TestCollection is not Xunit.v3.IXunitTestCollection collection)
        {
            return;
        }

        var definition = collection.CollectionDefinition?.GetCustomAttributes(typeof(CollectionDefinitionAttribute), false)
            .OfType<CollectionDefinitionAttribute>().SingleOrDefault();
        if (definition is not { DisableParallelization: true })
        {
            throw new InvalidOperationException(
                $"A host under the path base '{pathBase}' changes every page rendered beside it: put "
                + $"{TestContext.Current.TestClass?.TestClassName} in a collection with DisableParallelization = true.");
        }
    }

    public static RaskTestHost Create<TApp>(
        Action<IServiceCollection>? configureServices = null,
        Action<IApplicationBuilder>? configureMiddleware = null,
        string pathBase = "",
        Action<RaskServerOptions>? configureServer = null,
        LiveDiffMode diffMode = LiveDiffMode.Auto,
        string? environment = null,
        Action<RaskCultureOptions>? configureCulture = null,
        bool endpointRouting = false,
        string? culture = null,
        string? timeZone = "Etc/UTC")
        where TApp : Component
    {
        RunsAloneUnderAPathBase(pathBase);

        // Defaults to whatever WebApplication picks (Production under test, absent an env var).
        // Pass `environment` to exercise the Development-gated dev-time behaviour.
        var builder = environment is null
            ? WebApplication.CreateBuilder()
            : WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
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
