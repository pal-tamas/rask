using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Rask.Core.Globalization;


namespace Rask.Server.Tests.App;

/// <summary>
///     <see cref="RaskApp"/> drives a real host over real HTTP.
/// </summary>
/// <remarks>
///     Deliberately not asserted by inspecting the service collection or the endpoint table. The whole
///     value of this type is the pipeline ORDER, and every ordering bug it exists to prevent — an endpoint
///     mapped after the catch-all, a health probe that 307s because it sits behind the HTTPS redirect —
///     looks perfectly correct in a list of registrations. They only show up when a request goes through.
///     So each test starts the app on a real port and asks it a question.
/// </remarks>

[Collection(RaskAppCollection.Name)]
public sealed class RaskAppTests
{
    // Port 0 lets the OS choose, and the bound address is read back off the server feature. A fixed port
    // would collide with the other suites on this machine, which is a documented source of red runs here.
    private static RaskApp NewApp(Action<RaskApp>? arrange = null)
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        arrange?.Invoke(app);
        return app;
    }

    private static string BaseAddress(WebApplication app) =>
        app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

    private static async Task<HttpResponseMessage> GetAsync(WebApplication app, string path)
    {
        using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };
        return await client.GetAsync(path);
    }

    [Fact]
    public async Task An_app_with_no_configuration_at_all_serves_its_root()
    {
        // The headline: this is the entire Program.cs of a working Rask app.
        var app = NewApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/");

            Assert.True(response.IsSuccessStatusCode, $"root answered {(int)response.StatusCode}");
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_app_with_no_configuration_serves_the_service_worker()
    {
        // The seam, not the parts. A push subscription is made through MDN's PushManager on the worker the
        // page registered, which on a Server host is served only by AddRaskPwa -- which nothing called
        // before the Pwa battery existed. A test asserting the REGISTRATIONS would have passed throughout;
        // this one asks the running server for the file.
        var app = NewApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/rask-sw.js");

            Assert.True(
                response.IsSuccessStatusCode,
                $"the service worker answered {(int)response.StatusCode}; "
                + "the page registers this URL and Navigator.ServiceWorker.Ready waits on it, so a failure "
                + "here is a runtime failure for every push subscription");

            // Status alone would prove nothing: MapRask ends in a catch-all serving the app for any
            // unmatched path, so an ABSENT worker answers 200 with HTML. The content type is the evidence.
            Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("push", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_app_with_no_configuration_is_installable()
    {
        // Name is `required` on WebAppManifest, so the default cannot be empty -- it is the app's own
        // name, which makes a freshly created app installable without configuring anything.
        var app = NewApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/rask/manifest.webmanifest");

            Assert.True(response.IsSuccessStatusCode, $"the manifest answered {(int)response.StatusCode}");

            var manifest = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains("\"name\"", manifest, StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Turning_the_pwa_battery_off_stops_serving_the_worker()
    {
        // Off means off: the battery is on by default, so the only evidence that `c.Pwa.Off()` does
        // anything is that the file stops being served.
        var app = NewApp(a => a.Configure(c => c.Pwa.Off())).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            // Not a 404: the catch-all still answers this path with the app itself. What must be gone is
            // the JavaScript — which is why the previous test checks the content type rather than the code.
            var response = await GetAsync(app, "/rask-sw.js");

            Assert.NotEqual("text/javascript", response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_app_with_no_configuration_serves_its_file_routes()
    {
        // The seam again: AddRaskStorage registers IFiles, but files.Url(...) and temporary links only work if the
        // routes are mapped too, and an app built on RaskApp writes no MapRaskStorage line. An unreadable token is
        // asked for because it is answered before the database is touched — a fresh app has no migrated table.
        var app = NewApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/_rask/files/not-a-token");

            // Without the route, the catch-all answers this path with the app itself: a 200 and HTML. The file
            // route's own answer is a 404 that is not a page — RaskApp's UseStatusCodePages gives it a short text
            // body — and it is never cached.
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoStore);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_app_without_a_database_maps_no_storage_routes()
    {
        var app = NewApp(a => a.Configure(c => c.Data.Off())).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/_rask/files/not-a-token");

            // No route any more, so the path falls through to the app's catch-all, which renders the page.
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task The_health_endpoint_answers_over_plain_http()
    {
        // It has to short-circuit BEFORE UseHttpsRedirection. `rask deploy` probes it internally over
        // plain HTTP with no X-Forwarded-Proto, so a redirected endpoint 307s to a port nothing listens
        // on and the blue-green swap is gated on a probe that can never succeed.
        var app = NewApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/health");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_endpoint_mapped_through_MapEndpoints_is_reachable()
    {
        // The seam works. What it is NOT is a fix for an ordering bug — see the test below, which maps
        // the same endpoint on the other side of the catch-all and gets the same answer.
        var app = NewApp(a => a.MapEndpoints(e => e.MapGet("/ping", () => "pong"))).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/ping");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("pong", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    // MVC discovers controllers from the ENTRY assembly, which under a test runner is testhost rather
    // than this one — a fact about the harness, not about the framework: a real app's entry assembly is
    // the app. Naming it is the whole adaptation; everything else about these apps is a default one.
    private static RaskApp NewApiApp(Action<RaskApp>? arrange = null)
    {
        // Through args rather than WebHost.UseSetting: the application name is host configuration, and
        // changing it after the builder exists throws ("Changing the host configuration using
        // WebApplicationBuilder.WebHost is not supported"). CreateBuilder(args) reads it before that.
        var app = RaskApp.Create(
            ["--applicationName", typeof(ProbeController).Assembly.GetName().Name!],
            b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));

        arrange?.Invoke(app);
        return app;
    }

    [Fact]
    public async Task An_API_controller_answers_with_no_wiring_at_all()
    {
        // The batteries claim: referencing Rask is what turns a battery on. The app below configures
        // nothing — no AddRaskApi, no MapRaskApi, no AddControllers — and the controller answers.
        var app = NewApiApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/api/probe/7");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("{\"value\":7}", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_unmatched_api_path_answers_404_rather_than_the_app()
    {
        // The half of the battery that is easy to get wrong by hand. Without it this request reaches
        // the catch-all and renders the app with a 200, and the caller's JSON parse fails a long way
        // from the cause.
        var app = NewApiApp().Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/api/nothing-here");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task The_API_battery_can_be_turned_off_like_any_other()
    {
        var app = NewApiApp(a => a.Configure(c => c.Api.Off())).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            // No controller, and no guard either — the request falls through to the app.
            var response = await GetAsync(app, "/api/probe/7");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("DOCTYPE", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_endpoint_mapped_after_UseRask_still_runs()
    {
        // This repo told itself for a long time that an endpoint mapped after MapRask "never runs — and
        // does not error either: the request renders the app where the author expected JSON", and said so
        // in RaskApp.MapEndpoints' own docs, in Rask.Spa.Hosting, in the scaffolded Program.cs and in the
        // comment that used to sit on the test above. Nothing pinned it, and it is not true.
        //
        // Rask's catch-all is a plain MapGet("/{**path}") — an ordinary endpoint, not a terminal
        // middleware and not MapFallback. Endpoint routing matches on PRECEDENCE, never on registration
        // order, and every route an app writes is more specific than a catch-all. So this test maps three
        // endpoints AFTER Build<TApp>() has already run MapRask, and all three answer.
        //
        // It exists to keep the false version from coming back into the docs.
        var app = NewApp().Build<MinimalApp>();

        app.MapGet("/ping", () => "pong");
        app.MapGet("/api/items/{id}", (int id) => Results.Json(new { id }));
        app.MapPost("/api/items", () => Results.Json(new { created = true }));

        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };

            var literal = await client.GetAsync("/ping", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, literal.StatusCode);
            Assert.Equal("pong", await literal.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            var parameterised = await client.GetAsync("/api/items/7", TestContext.Current.CancellationToken);

            Assert.Equal("{\"id\":7}", await parameterised.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            // The catch-all is MapGet, so a POST proves the verb is not what saves this either.
            var posted = await client.PostAsync("/api/items", content: null, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal("{\"created\":true}", await posted.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_unmatched_route_still_reaches_the_app_rather_than_the_mapped_endpoints()
    {
        // The other half of the ordering: user endpoints go first, but they must not swallow the
        // catch-all. If they did, every page in the app would 404.
        var app = NewApp(a => a.MapEndpoints(e => e.MapGet("/ping", () => "pong"))).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            var response = await GetAsync(app, "/some/deep/page");

            Assert.True(response.IsSuccessStatusCode, $"deep route answered {(int)response.StatusCode}");
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Forwarded_headers_are_not_trusted_unless_the_app_says_so()
    {
        // BehindProxy is the one host default that stays opt-in: trusting these headers from an arbitrary
        // client lets it forge its own IP, and only the deployment knows whether a proxy is really there.
        // Off, the header must not reach Request.Scheme — asserted through the app rather than by reading
        // options back, because what matters is whether the middleware ran.
        string? scheme = null;
        var app = NewApp(a => a.MapEndpoints(e => e.MapGet("/scheme", (HttpContext ctx) =>
        {
            scheme = ctx.Request.Scheme;
            return ctx.Request.Scheme;
        }))).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };
            client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

            await client.GetAsync("/scheme", TestContext.Current.CancellationToken);

            Assert.Equal("http", scheme);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Behind_a_proxy_the_forwarded_scheme_is_honoured()
    {
        string? scheme = null;
        var app = NewApp(a =>
        {
            a.Configure(c => c.BehindProxy = true);
            a.MapEndpoints(e => e.MapGet("/scheme", (HttpContext ctx) =>
            {
                scheme = ctx.Request.Scheme;
                return ctx.Request.Scheme;
            }));
        }).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };
            client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

            await client.GetAsync("/scheme", TestContext.Current.CancellationToken);

            Assert.Equal("https", scheme);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_host_wired_by_hand_believes_its_proxy_when_the_setting_says_one_is_there()
    {
        // TA and Eszaf call AddRask()/MapRask() themselves, never RaskApp (#1285); AddRask alone must read the setting.
        string? scheme = null;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
        builder.WebHost.UseSetting("Rask:BehindProxy", "true");
        builder.Services.AddRask();
        var app = builder.Build();
        app.MapGet("/scheme", (HttpContext ctx) => scheme = ctx.Request.Scheme);
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };
            client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
            await client.GetAsync("/scheme", TestContext.Current.CancellationToken);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("https", scheme);
    }

    [Fact]
    public async Task Behind_a_proxy_the_forwarded_chain_is_read_once_not_twice()
    {
        // RaskApp's own BehindProxy and the startup filter are one middleware: a second pass would take the NEXT hop
        // of X-Forwarded-For off the chain and name the wrong visitor.
        IPAddress? visitor = null;
        var app = NewApp(a =>
        {
            a.Configure(c => c.BehindProxy = true);
            a.MapEndpoints(e => e.MapGet("/visitor", (HttpContext ctx) =>
            {
                visitor = ctx.Connection.RemoteIpAddress;
                return "ok";
            }));
        }).Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };
            client.DefaultRequestHeaders.Add("X-Forwarded-For", "198.51.100.1, 203.0.113.7");
            await client.GetAsync("/visitor", TestContext.Current.CancellationToken);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(IPAddress.Parse("203.0.113.7"), visitor);
    }

    [Fact]
    public async Task A_proxy_in_another_container_is_believed_about_the_scheme_and_the_visitor()
    {
        // Caddy under `rask deploy` reaches the app from its own container's address, never loopback, which is
        // all ASP.NET trusts by default (TA, 2026-11-04). The middleware itself, fed that request.
        string? scheme = null;
        IPAddress? visitor = null;
        var middleware = new Microsoft.AspNetCore.HttpOverrides.ForwardedHeadersMiddleware(
            ctx =>
            {
                scheme = ctx.Request.Scheme;
                visitor = ctx.Connection.RemoteIpAddress;
                return Task.CompletedTask;
            },
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
            Microsoft.Extensions.Options.Options.Create(Rask.Server.Http.ProxyHeaders.Options()));
        var request = new DefaultHttpContext();
        request.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.3");
        request.Request.Scheme = "http";
        request.Request.Headers["X-Forwarded-Proto"] = "https";
        request.Request.Headers["X-Forwarded-For"] = "203.0.113.7";

        await middleware.Invoke(request);

        Assert.Equal("https", scheme);
        Assert.Equal(IPAddress.Parse("203.0.113.7"), visitor);
    }

    [Fact]
    public async Task The_setting_rask_deploy_writes_trusts_the_proxy_with_no_code()
    {
        // `rask deploy` puts Caddy in front and sets Rask__BehindProxy=true; the scaffold's Program.cs says nothing.
        string? scheme = null;
        var app = RaskApp.Create([], b =>
        {
            b.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            b.WebHost.UseSetting("Rask:BehindProxy", "true");
        });
        app.MapEndpoints(e => e.MapGet("/scheme", (HttpContext ctx) => scheme = ctx.Request.Scheme));
        var built = app.Build<MinimalApp>();
        await built.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(built)) };
            client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
            await client.GetAsync("/scheme", TestContext.Current.CancellationToken);
        }
        finally
        {
            await built.StopAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("https", scheme);
    }

    [Fact]
    public void The_health_endpoint_reports_the_live_session_pool()
    {
        var app = NewApp().Build<MinimalApp>();

        var checks = app.Services
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations.Select(r => r.Name);

        Assert.Contains("rask_live_sessions", checks);
    }

    [Fact]
    public async Task An_app_with_an_icon_installs_with_it()
    {
        var webRoot = Directory.CreateTempSubdirectory("rask-icon-").FullName;
        await File.WriteAllTextAsync(Path.Combine(webRoot, "icon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>", TestContext.Current.CancellationToken);
        var app = RaskApp.Create(["--webroot", webRoot], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"))
            .Build<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        string manifest;
        try
        {
            manifest = await (await GetAsync(app, "/rask/manifest.webmanifest")).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
            Directory.Delete(webRoot, recursive: true);
        }

        Assert.Contains("icon.svg", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void Cultures_named_in_Configure_actually_reach_the_app()
    {
        // AddRask's options go in with TryAddSingleton, so the FIRST call wins and any later one is
        // silently discarded — which is exactly what RASK060 reports. Create must therefore NOT call
        // AddRask: if it did, the culture list would be frozen empty before Configure ran, and the app
        // would ship with no languages while its Program.cs plainly listed two.
        var app = NewApp(a => a.Configure(c =>
        {
            c.Cultures.Add("en");
            c.Cultures.Add("hu");
        })).Build<MinimalApp>();

        var cultures = app.Services.GetRequiredService<RaskCultureOptions>().SupportedCultures;

        Assert.Equal(["en", "hu"], cultures);
    }

    [Fact]
    public void An_app_that_names_no_culture_leaves_localization_off()
    {
        var app = NewApp().Build<MinimalApp>();

        Assert.Empty(app.Services.GetRequiredService<RaskCultureOptions>().SupportedCultures);
    }

    [Fact]
    public void The_host_defaults_still_apply_through_the_facade()
    {
        // RaskApp.Create calls AddRask, so everything Phase A moved into the framework comes with it.
        var app = NewApp().Build<MinimalApp>();

        var options = app.Services
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.Extensions.Hosting.HostOptions>>()
            .Value;

        Assert.True(options.ServicesStopConcurrently);
        Assert.True(options.ShutdownTimeout < TimeSpan.FromSeconds(20));
    }
}
