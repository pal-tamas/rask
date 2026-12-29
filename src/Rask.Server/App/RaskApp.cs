using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Auth;
using Rask.Core;
using Rask.Core.Live;
using Rask.Data;
using Rask.Server;
using Rask.Server.Diagnostics;
using Rask.Spa.Hosting;

namespace Rask;

/// <summary>
///     The app and its host: <c>Program.cs</c> in a few lines. Everything of Rask is on; endpoints for a partner, a phone or a webhook are
///     ASP.NET's own, written beside it.
/// </summary>
/// <remarks>
///     <para>
///         Inside an endpoint the calls of a page work: <c>Order.Where(…)</c>, <c>Order.Create(…)</c>, <c>User.Current</c>, in the
///         caller's tenant and by the aggregate's own rules. Who may call it is said as ASP.NET says it, with
///         <c>RequireAuthorization()</c> or <c>[Authorize]</c>.
///     </para>
///     <list type="table">
///         <listheader><term>Refused with</term><description>The answer, as a problem document</description></listheader>
///         <item><term><c>NotFound</c></term><description>404</description></item>
///         <item><term><c>Conflict</c></term><description>409</description></item>
///         <item><term><c>Forbidden</c></term><description>403, or 401 for nobody signed in</description></item>
///         <item><term>a value object or a rule</term><description>422, with each sentence under its field in <c>errors</c></description></item>
///         <item><term>anything else thrown</term><description>500, and what happened only in the log</description></item>
///     </list>
///     <para>
///         Controllers work too: <c>AddControllers()</c> on the services and <c>e.MapControllers()</c> in <c>MapEndpoints</c>. Settings
///         stand in <c>appsettings.json</c> under <c>Rask</c>; <c>Configure</c> is for what only code can say.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Handing an aggregate back as the answer. Select what the caller may see, as above: a new property is then never sent by
///         accident.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.AspNetCore.Builder;
/// using Microsoft.AspNetCore.Http;
///
/// public sealed partial record Reference(string Value) : Text(Value, MaxLength: 20);
///
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public Reference Reference { get; private set; }
///     public bool Open { get; private set; } = true;
///
///     public static Task<Order> Create(Reference reference) => Create<Order>(() => new Order { Reference = reference });
/// }
///
/// public sealed record NewOrder(Reference Reference);
///
/// public static class Program
/// {
///     public static void Main(string[] args) =>
///         RaskApp.Create(args)
///             .MapEndpoints(e =>
///             {
///                 var orders = e.MapGroup("/api/orders").RequireAuthorization();
///                 orders.MapGet("/", async () => await Order.Where(o => o.Open).Select(o => new { o.Id, o.Reference }));
///                 orders.MapPost("/", async (NewOrder body) =>
///                 {
///                     var order = await Order.Create(body.Reference);
///                     return TypedResults.Created($"/api/orders/{order.Id}", new { order.Id });
///                 });
///             })
///             .Run<App>();
/// }
///
/// public sealed partial class App : Component
/// {
///     protected override Component? Render() => Main[Outlet];
/// }
///     ]]></code>
/// </example>
/// <page address="http-endpoints" title="Program.cs and HTTP endpoints" group="Backend services" order="10" steps="none" search="Minimal APIs over EF Core aggregates in .NET" />
public sealed partial class RaskApp
{
    private readonly WebApplicationBuilder _builder;
    private readonly List<Action<IEndpointRouteBuilder>> _endpoints = [];
    private readonly RaskAppOptions _options = new();

    // The process arguments, for the one place that reads them itself: `dotnet App.dll rask db migrate` runs a command
    // instead of the server (AppCommand).
    private string[] _args = [];

    private RaskApp(WebApplicationBuilder builder) => _builder = builder;

    /// <summary>The application's services. The same collection <see cref="WebApplicationBuilder"/> exposes.</summary>
    public IServiceCollection Services => _builder.Services;

    /// <summary>The application's configuration.</summary>
    public IConfiguration Configuration => _builder.Configuration;

    /// <summary>The host environment.</summary>
    public IWebHostEnvironment Environment => _builder.Environment;

    /// <summary>Creates the host with Rask's services registered and its host defaults applied.</summary>
    /// <param name="args">The process arguments, forwarded to <see cref="WebApplication.CreateBuilder(string[])"/>.</param>
    /// <param name="configure">
    /// An escape hatch onto the underlying <see cref="WebApplicationBuilder"/>, run before <c>AddRask</c> —
    /// for anything ASP.NET-shaped that has no place on this type.
    /// </param>
    [MethodImpl(MethodImplOptions.NoInlining)] // GetCallingAssembly must see Program.cs's assembly, not this one's caller's
    public static RaskApp Create(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        // NOT AddRask — that waits for Build. Its options go in with TryAddSingleton, so the first call
        // wins and a second one is silently discarded (RASK060). Calling it here would freeze the culture
        // list and the render-mode ceiling before Configure had a chance to say anything, and the app
        // would ship with no languages while its Program.cs plainly listed some.
        // The live-session pool reports on it: Degraded at 80% of MaxSessions, Unhealthy once new sessions are
        // refused, so a full host says so instead of answering a bare "up".
        builder.Services.AddHealthChecks().AddRaskLiveSessions();

        // The app is whoever wrote this line. Its migrations live there, and Rask's own context has to be
        // told so: EF looks for them in the context's assembly by default, which is this package. The entry
        // assembly would say the same in production and lie under `dotnet ef`, whose entry point is ef.dll.
        var app = new RaskApp(builder) { _args = args ?? [] };
        app._options.AppAssembly = Assembly.GetCallingAssembly();

        // Before any Configure, so what Program.cs says about toasts wins over appsettings.
        ReadToasts(builder.Configuration.GetSection("Rask:Toasts"), app._options.Toasts);
        return app;
    }

    private static void ReadToasts(IConfigurationSection section, ToastOptions toasts)
    {
        if (Enum.TryParse<Ui.ToastPosition>(section["Position"], ignoreCase: true, out var position))
        {
            toasts.Position = position;
        }


        if (TimeSpan.TryParse(section["Duration"], System.Globalization.CultureInfo.InvariantCulture, out var duration) &&
            duration > TimeSpan.Zero)
        {
            toasts.Duration = duration;
        }
    }

    /// <summary>Says how this app differs from a default one — which batteries it does without, and how the rest are set up.</summary>
    public RaskApp Configure(Action<RaskAppOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configure(_options);
        return this;
    }

    /// <summary>
    /// Maps your own endpoints — a named place for them, next to the rest of the app's composition.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is a place, not a fix. Endpoint routing matches on <em>precedence</em>, never on registration
    /// order, and Rask's catch-all is the least specific pattern there is (<c>/{**path}</c>), so a route
    /// mapped after <c>MapRask</c> still wins for the paths it names. Mapping through here rather than on
    /// the built <see cref="WebApplication"/> buys ordering only against genuine <em>middleware</em>, and
    /// keeps the app's endpoints in one readable spot.
    /// </para>
    /// <para>
    /// What the catch-all does swallow is a request matching <b>nothing</b>: an API path with a typo, or one
    /// whose route was deleted, renders the app. Rask claims no address of the app's — see
    /// <c>https://rask.sh/docs/guides/http-endpoints/</c>.
    /// </para>
    /// </remarks>
    public RaskApp MapEndpoints(Action<IEndpointRouteBuilder> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _endpoints.Add(map);
        return this;
    }

    /// <summary>Builds the pipeline and runs the app, with <typeparamref name="TApp"/> as the root component.</summary>
    /// <remarks>
    /// Started as <c>dotnet App.dll rask &lt;command&gt;</c> — <c>rask db migrate</c> — it runs that
    /// command against the app's database instead, and exits with its code; the server is never started.
    /// </remarks>
    public void Run<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
        string pathBase = "")
        where TApp : Component
        => RunOrCommand(Build<TApp>(pathBase));

    /// <summary>Builds the <see cref="WebApplication"/> and applies the pipeline, without running it.</summary>
    public WebApplication Build<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
        string pathBase = "")
        where TApp : Component
    {
        // The app's assembly lists the classes its pages ask for (AppServiceRegistry) from its module initializer, which
        // has to have run before AddRask reads the list — an App in a library Program.cs has not touched yet included.
        RuntimeHelpers.RunModuleConstructor(typeof(TApp).Module.ModuleHandle);

        // The head every page starts with — the kit's dark-mode script and stylesheets — so App.cs is a title and a router.
        // Only here, not in AddRask: a hand-wired host writes its own document and keeps it.
        // The app sheet's link carries its content hash (?v=), so a browser keeps it until a rebuild changes it.
        var app = BuildHost(services =>
            services.TryAddSingleton(sp =>
            {
                var stylesheet = sp.GetRequiredService<Rask.Server.Http.AppStylesheet>();
                return RaskDocument.For(typeof(TApp).Assembly, kit: true, _options.Toasts, () => stylesheet.Hash);
            }));

        MapEndpoints<TApp>(app, pathBase);
        return app;
    }

    /// <summary>
    /// Builds the pipeline and runs the app as the server of a browser app: every battery, the endpoints the browser
    /// app calls, and the app itself — the bundle a TypeScript <c>client/</c> builds
    /// into — instead of a root component.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The whole <c>Program.cs</c> of a React, Vue or other TypeScript front end's host:
    /// </para>
    /// <example>
    /// <code>
    /// RaskApp.Create(args).Serve();
    /// </code>
    /// </example>
    /// <para>
    /// Everything <see cref="Run{TApp}"/> does except render pages. The browser app owns every path nothing else
    /// claims — <c>MapRaskSpa</c>'s fallback, mapped last — so a refresh or a deep link on a client-side route
    /// still lands on it. The operator console keeps <c>/_rask</c>, the accounts API <c>/api/auth</c> when the auth battery is, and the storage and push routes
    /// theirs. The PWA battery is the browser app's here (the front end's own manifest and worker): the server serves no manifest or worker of its own,
    /// because a route for <c>rask-sw.js</c> would answer before the bundle's own file.
    /// </para>
    /// </remarks>
    public void Serve() => RunOrCommand(BuildServe());

    // The command the process was started with, when it was (AppCommand), else the server.
    private void RunOrCommand(WebApplication app)
    {
        if (AppCommand.Names(_args))
        {
            System.Environment.ExitCode = AppCommand.RunAsync(app.Services, _args, Console.Out, Console.Error, CancellationToken.None)
                .GetAwaiter().GetResult();
            return;
        }

        app.Run();
    }

    /// <summary>What <see cref="Serve"/> runs: the browser app's server, built and not yet started.</summary>
    internal WebApplication BuildServe()
    {
        // The browser app's, not this host's — see Serve.
        _options.BrowserOwnsPwa = true;

        var app = BuildHost(services =>
        {
            // Compression and the host defaults for the bundle. No RaskDocument: nothing here renders a page but
            // the mounted console, which brings its own.
            services.AddRaskSpaHost();
        });

        MapServeEndpoints(app);
        return app;
    }

    private WebApplication BuildHost(Action<IServiceCollection> hostServices)
    {
        // BehindProxy in code says what Rask:BehindProxy says in configuration; the one startup filter reads the setting.
        if (_options.BehindProxy)
        {
            _builder.Configuration[Rask.Server.Http.ProxyHeaders.Setting] = "true";
        }

        AddLiveRuntime();

        // The batteries, LAST — after every Configure block and after anything Program.cs registered
        // itself. Both halves matter: the off-switches are only known now, and every AddRaskX is
        // idempotent, so an app that called one directly has already won.
        RaskBatteryWiring.Apply(_builder, _options);

        hostServices(_builder.Services);

        // Last, so its StartingAsync runs after every other one, the start's migrations among them: the first-use work
        // done before the host listens, and so before /health answers (RaskWarmUp).
        _builder.Services.AddHostedService(static sp => sp.GetRequiredService<RaskWarmUp>());

        var app = _builder.Build();

        BindAppServices(app);
        UseHostPipeline(app);
        UseRequestScope(app);

        return app;
    }

    private void AddLiveRuntime()
    {
        // The live runtime, now that Configure has had its say. One call, because a second is dropped.
        _builder.AddRask(
            configure: o => _options.Live.Apply(o),
            configureServer: o => _options.Server.Apply(o),
            // The same shape AddRask(culture: …) gives a host wired by hand: the first language named is the default.
            configureCulture: _options.Cultures.Count == 0
                ? null
                : c => AppLanguages.Apply(c, [.. _options.Cultures]),
            // The code's choice, else appsettings.json's (Rask:TimeZone, Rask:StoredTimes), as a new app's scaffold sets them.
            timeZone: _options.TimeZone ?? _builder.Configuration[ClockSettings.TimeZone],
            storedTimes: _options.StoredTimes ?? ClockSettings.StoredTimesOf(_builder.Configuration));
    }

    private static void BindAppServices(WebApplication app)
    {
        // Hand the model surface its factory, so `Product.Where(…)` works with nothing injected and
        // nothing configured. Conditional on a binding existing, which is
        // the Data battery having been wired — an app with `c.Data.Off()` has no database to point at.
        if (app.Services.GetService<AmbientContextBinding>() is not null)
        {
            // Points BOTH halves: the aggregates at the app's context, and `Order.Where(…)` at the read
            // context registered beside it in RaskBatteryWiring.
            Db.Configure(app.Services);
        }
    }

    private void UseHostPipeline(WebApplication app)
    {
        // The proxy's headers are not read here: AddRask's startup filter (Http.ProxyHeaders) puts them ahead of
        // everything, for a hand-wired host too, and BuildHost has written BehindProxy into the setting it reads.

        // Terminal middleware, so it short-circuits before UseHttpsRedirection and answers over plain HTTP.
        // `rask deploy` probes this internally with no X-Forwarded-Proto, where a redirected endpoint would
        // 307 to a port nothing is listening on and fail the blue-green gate.
        app.UseHealthChecks(_options.HealthPath);

        // A request that is not a page answers a problem document; a browser's navigation re-executes the error page.
        Rask.Server.Errors.ProblemAnswers.Use(app, _options.ErrorPath);

        // Inside the exception handler, so a value object refused in a JSON body is a 422 on every endpoint.
        RaskApiValidation.UseRefusedBodies(app);
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();

        // MapStaticAssets THROWS when the build produced no static-asset manifest, which is ordinary for a
        // host that is not a Web SDK project — a test host above all. As the default path, failing to boot
        // there with a stack trace from inside routing is a poor first experience.
        var manifest = Path.Combine(
            AppContext.BaseDirectory, $"{app.Environment.ApplicationName}.staticwebassets.endpoints.json");
        if (File.Exists(manifest))
        {
            app.MapStaticAssets();
        }
        else if (app.Services.GetService<ILoggerFactory>()?.CreateLogger("Rask") is { } assetLogger)
        {
            NoAssetManifest(assetLogger, manifest);
        }

        // Give a bare status code — a 404 from an unmatched route — a readable body instead of a blank page.
        app.UseStatusCodePages();
    }

    private void UseRequestScope(WebApplication app)
    {
        // Before anything opens the database: a restore that runs after the first query has already lost,
        // and the failure is a fresh empty database on a machine that was supposed to have recovered.
        if (_options.RunBeforeDatabaseOpens is { } restore)
        {
            restore(app.Services).GetAwaiter().GetResult();
        }

        // Must precede MapRask so HttpContext.User is populated on the initial GET and the WebSocket
        // upgrade — otherwise the principal is empty at both and every authorized page challenges
        // (RASK024). Conditional, because UseAuthentication throws when no scheme is registered.
        if (app.Services.GetService<IAuthenticationSchemeProvider>() is not null)
        {
            app.UseAuthentication();
            app.UseAuthorization();
        }

        // Makes the request's services ambient for the data layer, as SessionDataScope does for a live
        // session's work: an API endpoint, a CQRS endpoint or a controller then reads User.Current, filters by
        // the signed-in tenant and stamps an insert with it — none of which can take a parameter, because a
        // read or a factory is a static call. After authentication, so the principal it hands over is real.
        if (app.Services.GetService<IServiceProviderIsService>()?.IsService(typeof(IPrincipalSource)) == true)
        {
            DataHostSeams.UseRequestScope(app);
        }
    }

    private void MapEndpoints<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
        WebApplication app, string pathBase)
        where TApp : Component
    {
        MapAppEndpoints(app);
        app.MapRask<TApp>(pathBase: pathBase);
        MapBatteryEndpoints(app);
    }

    private void MapServeEndpoints(WebApplication app)
    {
        MapAppEndpoints(app);

        // Register, sign in, sign out and /me as JSON under /api/auth: the browser app has no server-rendered sign-in
        // page to post to, so these are its accounts. Only when the battery found a user type to wire.
        if (app.Services.GetService<IServiceProviderIsService>()?.IsService(typeof(AuthOptions)) == true)
        {
            app.MapRaskAuth();
        }

        // The operator console and the devtools under their own prefixes, with no catch-all of the host's own.
        app.MapRaskMounts();
        MapBatteryEndpoints(app);

        // LAST, because its fallback answers every path nothing above claims.
        app.MapRaskSpa();
    }

    private void MapAppEndpoints(WebApplication app)
    {
        // Mapped into a group rather than straight onto the app, so the validation convention reaches
        // every minimal API this app writes. There is no such thing as a global endpoint filter in
        // ASP.NET — a convention only reaches what is mapped into the group carrying it — so without this
        // a body's Rules() would run on a controller and silently not on a MapPost next to it. An empty prefix changes no route.
        if (_endpoints.Count > 0)
        {
            var group = app.MapGroup(string.Empty);

            group.RequireRaskValidation();

            foreach (var map in _endpoints)
            {
                map(group);
            }
        }
    }

    private static void MapBatteryEndpoints(WebApplication app)
    {
        // The routes that serve public files and the temporary links the app signs itself. After MapRask
        // (MapRaskMounts under Serve), which sets the path base they live under; routing precedence, not order,
        // is what keeps the literal /_rask/files prefix ahead of the catch-alls. Only when storage was actually wired — turning the
        // database off takes it with it.
        if (app.Services.GetService<IServiceProviderIsService>()?.IsService(typeof(Storage.IFiles)) == true)
        {
            Storage.RaskStorageEndpointExtensions.MapRaskStorage(app);
        }

        // The endpoints a WebAssembly client or a SPA subscribes through (/_rask/push/key, /subscribe, /unsubscribe).
        // After MapRask for the same reason as the file routes: it sets the path base they live under.
        if (app.Services.GetService<IServiceProviderIsService>()?.IsService(typeof(WebPush.IPush)) == true)
        {
            WebPush.RaskPushEndpointExtensions.MapRaskPush(app);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "No static-asset manifest at {Manifest}, so wwwroot is not being served. Expected for a "
        + "test host; in a real app it means the project is not using the Web SDK.")]
    private static partial void NoAssetManifest(ILogger logger, string manifest);
}
