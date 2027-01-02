using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.WebSockets;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Microsoft.Net.Http.Headers;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Authorization;
using Rask.Core.Browser;
using Rask.Core.Components;
using Rask.Core.Diagnostics;
using Rask.Core.Diagnostics.DevTools;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.HotReload;
using Rask.Core.Http;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Core.ScopedAssets;
using Rask.Core.Shutdown;
using Rask.Hosting.Shared;
using Rask.Server.Authentication;
using Rask.Server.DevTools;
using Rask.Server.Diagnostics;
using Rask.Server.Files;
using Rask.Server.Hibernation;
using Rask.Server.Forms;
using Rask.Server.Http;
using Rask.Server.JSInterop;
using Rask.Server.Transport;
using Rask.Values;
using static Rask.Markup;
using IQueryCollection = Microsoft.AspNetCore.Http.IQueryCollection;
using QueryCollection = Rask.Core.Routing.QueryCollection;
using QueryString = Rask.Core.Routing.QueryString;

namespace Rask.Server;

/// <summary>
///     Puts Rask pages into an ASP.NET Core app you already have, under a prefix of their own. The old pages and its API stay as they are,
///     and move over one at a time.
/// </summary>
/// <remarks>
///     <para>
///         Each side answers its own addresses. The old app links to a moved page with an ordinary <c>&lt;a href="/new/orders"&gt;</c>;
///         a Rask page goes back with <c>Go.Out("/tenants")</c>, which adds no prefix. Routes, links and the query are written without
///         it: <c>Routes.OrdersPage()</c> is <c>/new/orders</c>.
///     </para>
///     <para>
///         Files under <c>wwwroot</c> are the app's to serve, so link them without the prefix: <c>Link.Href("/css/app.css")</c>.
///         <c>AppStylesheet</c> knows its own address.
///     </para>
///     <para><b>Before the first page moves</b></para>
///     <list type="table">
///         <listheader><term>The app has</term><description>Do</description></listheader>
///         <item><term>its token in the browser's <c>localStorage</c></term><description>set a cookie at the sign-in too: a page is asked for before any script runs</description></item>
///         <item><term>services that read <c>IHttpContextAccessor</c></term><description>give them the user another way: a live page has no request after the first</description></item>
///         <item><term>a sign-in page of its own</term><description>name it in <c>Rask:Server:SignInPath</c></description></item>
///     </list>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>[Route]</c> with no <c>using Rask.Core.Routing;</c> in a page file. ASP.NET has a <c>Route</c> too, for controllers, and the
///         build says that it is no attribute class.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.AspNetCore.Builder;
///
/// public static class Program
/// {
///     public static void Main(string[] args)
///     {
///         var builder = WebApplication.CreateBuilder(args);
///         builder.AddRask();
///
///         var app = builder.Build();
///         app.UseWebSockets();
///         app.MapRask<App>(pathBase: "/new");
///         app.Run();
///     }
/// }
///
/// public sealed partial class App : Component
/// {
///     protected override Component? Render() => Main[Router];
/// }
///     ]]></code>
/// </example>
/// <page address="beside-an-app" title="Beside an app you have" group="Frontend" order="21" steps="none" search="Add C# pages to an existing ASP.NET Core app" />
public static partial class RaskEndpointExtensions
{
    private const string RuntimePath = "/rask/rask.js";

    // The behaviour hooks, which the runtime loads from beside itself when a page first asks for one: rask-hooks.js,
    // and under its name the scripts single components need. That is how the runtime finds them (rask-hook-loader.ts).
    private const string HooksPath = "/rask/rask-hooks";
    private const string WebSocketPath = "/rask/ws";

    // The HTTP fallback, for a client whose WebSocket never opened: frames come down the stream, the
    // client's own frames go up as POSTs, and the leave request says a tab is gone without waiting for a timeout.
    // The session id is the bearer secret, so it rides the Rask-Session header and never the path, where request
    // logs and proxies write it down. A runtime from before kept it in the path ({sessionId}): a tab open across
    // the deploy still reaches its session that way.
    private const string StreamPath = "/_rask/stream";
    private const string SendPath = "/_rask/send";
    private const string LeavePath = "/_rask/leave";
    private const string BeforeHeader = "/{sessionId}";
    private const string SessionHeader = "Rask-Session";
    private const string UploadPath = "/_rask/upload";
    private const string DownloadPath = "/_rask/download";

    // PWA endpoints, mapped only when AddRaskPwa registered a RaskPwaState. The manifest is under /rask/, and
    // the service worker is served at the app root (NOT under /rask/) so its default control scope covers
    // the whole app — a SW under /rask/ could only intercept /rask/* requests.
    internal const string ManifestPath = "/rask/manifest.webmanifest";
    internal const string ServiceWorkerPath = "/rask-sw.js";

    // The WS receive-loop / session-lifecycle safety limits (frame size &amp; rate caps, pending-handler
    // count &amp; bytes, handler + idle-socket timeouts, reconnect grace periods) live on a per-host
    // RaskServerLimits singleton — resolved once per connection, read on the hot path via instance
    // fields — instead of process-global statics. See RaskServerLimits / RaskServerOptions.
    // A fixed, content-free payload — written as a literal rather than JsonSerializer.Serialize(anonymous)
    // so it needs no reflection-based serialization. Under NativeAOT (reflection JSON disabled) the
    // serializer call threw at static-init and crashed MapRask before the host could start.
    private static readonly byte[] SessionUnknownPayload =
        Encoding.UTF8.GetBytes("""{"type":"session","status":"unknown"}""");


    // HTTP methods accepted by the per-component asset endpoint. GET serves the body, and
    // HEAD returns the same headers with no body (handled by Results.Bytes internally).
    // POST/PUT/DELETE/PATCH not listed → ASP.NET returns 405 Method Not Allowed.
    private static readonly string[] _assetMethods = ["GET", "HEAD"];

    /// <summary>
    ///     Registers the Rask server-side live-rendering services (session store, routing,
    ///     authentication, file upload/download, <see cref="IJSRuntime" /> bridge, and the live
    ///     runtime script). Call this in <c>ConfigureServices</c>, then
    ///     <see cref="MapRask{TApp}(WebApplication, string, string)" />
    ///     in the pipeline. The session Rask authenticates is a cookie, and the <c>Rask.Auth</c>
    ///     battery owns that scheme — <c>AddRask</c> itself carries no auth options object.
    /// </summary>
    /// <param name="services">The service collection to add Rask services to.</param>
    /// <param name="configure">
    ///     Optional per-app live-runtime options shared by the Server and WASM runtimes (diff mode,
    ///     path base, session cap, scoped-asset preload). Applied after the <c>Rask:Live</c> configuration
    ///     section, so code wins. When both are absent, framework defaults apply
    ///     (<see cref="Rask.Core.Live.LiveDiffMode.Auto" />, no path base, uncapped).
    /// </param>
    /// <param name="configureServer">
    ///     Optional server-host-only limits (<see cref="RaskServerOptions" />): the WebSocket
    ///     frame-size / frame-rate / pending-handler caps and the session grace periods. Applied after the
    ///     <c>Rask:Server</c> configuration section (<c>Rask__Server__SessionGracePeriod=00:00:20</c> in the
    ///     environment works), so code wins. An out-of-range value fails the host's start, naming the key.
    /// </param>
    /// <param name="configureCulture">
    ///     The languages this app ships, and how a visitor's is chosen. Leaving it unset — the default —
    ///     keeps culture support off, and the rendered document is byte-for-byte what it was before:
    ///     <c>&lt;html lang="en"&gt;</c> with no <c>dir</c>.
    ///     <code>
    ///     services.AddRask(configureCulture: c =&gt;
    ///     {
    ///         c.SupportedCultures.Add(Culture.En);   // the first entry is the default
    ///         c.SupportedCultures.Add(Culture.Hu);
    ///     });
    ///     </code>
    /// </param>
    /// <param name="culture">
    ///     The language this app is written in — the one line a single-language app needs:
    ///     <code>
    ///     services.AddRask(culture: Culture.Hu);
    ///     </code>
    ///     Naming it in code also carries its CLDR data (country and currency names, lists, relative times) into the app.
    ///     An app says it in appsettings.json instead — <c>"Rask": { "Cultures": [ "hu" ] }</c> — and this overrides that.
    ///     It joins <see cref="RaskCultureOptions.SupportedCultures" /> (after any <c>Rask:Cultures</c> lists) and
    ///     becomes the <see cref="RaskCultureOptions.DefaultCulture" />, so every request renders in it, whatever the
    ///     browser asks for. The framework's own text follows — the kit's pager and pickers, and the validation
    ///     messages a form writes, from the <c>Resources/RaskStrings.{culture}.json</c> catalogs (<c>Rask.Ui</c> ships
    ///     Hungarian). Applied before <paramref name="configureCulture" />, which can still add other languages.
    /// </param>
    /// <param name="timeZone">
    ///     The zone of the clock on the app's wall, as an IANA id — the one line an app needs for its times to be its
    ///     users', whatever the server's own zone is:
    ///     <code>
    ///     services.AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest");
    ///     </code>
    ///     <see cref="Clock.Today" /> and a moment's <c>Day</c> read it, and <c>Format.Day</c>/<c>Format.Moment</c>
    ///     show a UTC moment on it. Unset, <c>Rask:TimeZone</c> in the host's configuration names it (appsettings.json:
    ///     <c>"Rask": { "TimeZone": "Europe/Budapest" }</c>); unset in both, the app's home region keeps it
    ///     (<see cref="RaskCulture.HomeRegion" />: <c>"Cultures": [ "hu" ]</c> is Europe/Budapest), and a region of several
    ///     zones (US, RU, BR, AU, CA, MX…) fails here, asking for <c>"TimeZone"</c>. Never the machine's: an app that names
    ///     no language runs on UTC. A zone the machine does not know fails here.
    /// </param>
    /// <param name="storedTimes">
    ///     How the database keeps moments: the UTC instant (<see cref="StoredTimes.Utc" />, the default when unset), or the wall
    ///     clock of <paramref name="timeZone" /> (<see cref="StoredTimes.Local" />) — for a database other programs write,
    ///     or one that kept its times so before:
    ///     <code>
    ///     services.AddRask(timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local);
    ///     </code>
    ///     Only the columns change: in code a moment is the UTC instant either way. <see cref="StoredTimes.Local" />
    ///     needs <paramref name="timeZone" />. Unset, <c>Rask:StoredTimes</c> in the host's configuration says it
    ///     (<c>"Local"</c> or <c>"Utc"</c>).
    /// </param>
    /// <returns>The same <paramref name="services" /> instance, for chaining.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="timeZone" /> names no zone this machine knows, or <paramref name="storedTimes" /> is
    ///     <see cref="StoredTimes.Local" /> and no zone is named.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     No zone is named and the app's home region keeps several (or none), or the app's first language names no
    ///     country CLDR knows.
    /// </exception>
    /// <remarks>
    ///     A host wired by hand calls <c>builder.AddRask(…)</c> on its builder instead
    ///     (RASK372): this overload registers the app's own classes its pages ask for here and now, so one of them the
    ///     app registers after this call sits beside a second registration.
    /// </remarks>
    public static IServiceCollection AddRask(this IServiceCollection services,
        Action<RaskLiveOptions>? configure = null,
        Action<RaskServerOptions>? configureServer = null,
        Action<RaskCultureOptions>? configureCulture = null,
        Culture? culture = null,
        string? timeZone = null,
        StoredTimes? storedTimes = null) =>
        AddRaskServices(services, appServicesNow: true, configure, configureServer, configureCulture, culture, timeZone,
            storedTimes);

    // AddRask's whole body. `appServicesNow` is false for the builder's AddRask, which registers the app's own classes
    // when the host is built instead (RaskHostBuilderExtensions).
    internal static IServiceCollection AddRaskServices(IServiceCollection services,
        bool appServicesNow,
        Action<RaskLiveOptions>? configure,
        Action<RaskServerOptions>? configureServer,
        Action<RaskCultureOptions>? configureCulture,
        Culture? culture,
        string? timeZone,
        StoredTimes? storedTimes)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (culture is not null)
        {
            var configured = configureCulture;
            configureCulture = c =>
            {
                AppLanguages.Apply(c, [culture]);
                configured?.Invoke(c);
            };
        }

        var cultures = AppCultures(services, configureCulture, ConfigureClock(services, timeZone, storedTimes));

        AddOptionsAndKeyRing(services, configure, configureServer);
        AddSessionHosting(services);
        AddSessionAndAppServices(services, cultures, appServicesNow);

        // Behind a proxy (Rask:BehindProxy, which `rask deploy` sets), its X-Forwarded-Proto/-For rewrite the request
        // FIRST — registered before every other startup filter, so a hand-wired host gets it as RaskApp does.
        Http.ProxyHeaders.Register(services);
        Http.AppCultureRequests.Register(services);
        Rask.Hosting.Shared.OwnPage.Register(services); // then the page cookie Rask's own endpoints ask back

        // The app's compiled stylesheet, compressed and cacheable, ahead of the app's own static files — so a
        // hand-wired host that calls UseStaticFiles() and writes its own <link> gets it too.
        Http.AppStylesheet.Register(services);

        AddDocument(services);

        // And the UI kit's precompiled sheet, out of the kit's assembly, at the address every page with the kit on and
        // no kit in its own sheet links (#1315) — so no app links a sheet nothing serves.

        // Errors by default: a request that is not a page — an endpoint, a controller — answers a problem document
        // when it throws, with a status from RaskServerOptions.Answer's table. MapRask puts the handler in the pipeline.
        Errors.ProblemAnswers.Add(services);
        // `dotnet App.dll rask …` (what `rask deploy` asks an image) answered instead of starting, however the host is wired.
        AppCommandLifetime.Register(services);

        // The first-use work done at start (RaskWarmUp). A RaskApp starts it, after its migrations; MapRask mounts its pages.
        services.TryAddSingleton<RaskWarmUp>();

        // What Rask.Pdf prints a page through: the first GET's own render, for a given user, without a socket.
        services.TryAddSingleton<Printing.ServerPrintablePages>();
        services.TryAddSingleton<Core.Printing.IPrintablePages>(static sp => sp.GetRequiredService<Printing.ServerPrintablePages>());

        // And the printer itself, when the app references Rask.Pdf: found by name, since Rask.Server cannot reference
        // it. Here rather than in RaskApp, so a hand-wired host prints with no call of its own; AddRaskPdf is idempotent.
        Core.Printing.PdfLoader.TryAttach(services);

        UnderATest(services);
        return services;
    }

    // What every document starts with: RaskApp's and a hand-wired host's alike. MapRask<TApp> names the app.
    private static void AddDocument(IServiceCollection services) =>
        services.TryAddSingleton(static sp =>
        {
            var sheet = sp.GetRequiredService<Http.AppStylesheet>();
            return RaskDocument.For(
                sp.GetRequiredService<HostLiveOptions>().App ?? System.Reflection.Assembly.GetEntryAssembly() ?? typeof(RaskDocument).Assembly,
                () => sheet.Hash);
        });

    private static void UnderATest(IServiceCollection services)
    {
        // A browser test started it, and counts what it presses (Pressed.Never).
        EndpointRecord.KeepIfTold();

        // A test is running this app's Program.cs (Rendered.Visit): a server that opens no socket, and the started app
        // handed to the test rather than served. Every Rask server app comes through here, however it is wired.
        if (AppCapture.Current is { } capture)
        {
            services.AddSingleton<IServer, CapturedServer>();
            services.AddSingleton<IHostedService>(sp => new CapturedHandOff(
                capture, sp, sp.GetRequiredService<IHostApplicationLifetime>()));
        }
    }

    private static void AddSessionAndAppServices(
        IServiceCollection services, AppCultureOptions? cultures, bool appServicesNow)
    {
        // What the host registers for a session is the session's; every other scoped service is made per event.
        var sessionServices = services.Count;
        AddSessionServices(services, cultures);
        SessionScoped.Since(services, sessionServices, SessionForwards);

        // The app's own classes its pages and components ask for (AppServiceRegistry): after the session's window, so each
        // is scoped exactly as a Program.cs AddScoped would be, and by TryAdd, so one Program.cs registered itself wins.
        if (appServicesNow)
        {
            AppServiceRegistry.AddTo(services);
        }
    }

    // The app's wall clock and how its database keeps moments: the zone first, which keeping the wall clock needs. What
    // the call names wins; else the configuration the host was built with says it (Rask:TimeZone, Rask:StoredTimes in
    // appsettings.json), so `AddRask()` with nothing named reads them as a RaskApp does; else the app's home region keeps
    // it (the first of Rask:Cultures: hu → Europe/Budapest), and a region of several zones fails — never the machine's.
    // A named zone is set here; the home region's, and how moments are stored (which may need it), as the culture
    // options are built (HomeRegionClock, AppCultures). Unset everywhere, moments are stored as the process has it: UTC.
    private static HomeRegionClock ConfigureClock(IServiceCollection services, string? timeZone, StoredTimes? storedTimes)
    {
        var configuration = ConfigurationOf(services);
        AmbientClock.HomeZone = null;

        var zoneNamed = true;
        if (timeZone is not null)
        {
            AmbientClock.Configure(timeZone, $"AddRask(timeZone: \"{timeZone}\")");
        }
        else if (configuration?[ClockSettings.TimeZone] is { Length: > 0 } configuredZone)
        {
            AmbientClock.Configure(configuredZone, $"{ClockSettings.TimeZone} \"{configuredZone}\"");
        }
        else
        {
            zoneNamed = false;
        }

        StoredTimes? stored = null;
        string? storedCall = null;
        if (storedTimes is { } named)
        {
            (stored, storedCall) = (named, $"AddRask(storedTimes: StoredTimes.{named})");
        }
        else if (configuration is not null && ClockSettings.StoredTimesOf(configuration) is { } configuredStored)
        {
            (stored, storedCall) = (configuredStored, $"{ClockSettings.StoredTimes} \"{configuredStored}\"");
        }

        return new HomeRegionClock(zoneNamed, stored, storedCall);
    }

    // The app's culture options, built once (AppCultureOptions) — now, from the configuration the host was built with,
    // since the wall clock needs its zone as AddRask returns; or, where that configuration is only a factory's, as the
    // container first asks for them. Null where the host registered its own instance, whose clock is applied now.
    private static AppCultureOptions? AppCultures(
        IServiceCollection services, Action<RaskCultureOptions>? configureCulture, HomeRegionClock clock)
    {
        if (services.LastOrDefault(static d => d.ServiceType == typeof(RaskCultureOptions) && !d.IsKeyedService)
                ?.ImplementationInstance is RaskCultureOptions registered)
        {
            clock.Apply(registered);
            return null;
        }

        var cultures = new AppCultureOptions(static (section, o) => BindCultures(section, o), configureCulture, clock);
        var configuration = ConfigurationOf(services);
        if (configuration is not null || !services.Any(static d => d.ServiceType == typeof(IConfiguration)))
        {
            _ = cultures.Build(configuration);
        }

        return cultures;
    }

    // The configuration the host was built with, which a WebApplicationBuilder registers as an instance before Program.cs
    // adds a service; null for a collection with none — a test's, or a design-time factory's that registered none.
    private static IConfiguration? ConfigurationOf(IServiceCollection services) =>
        services.LastOrDefault(static d => d.ServiceType == typeof(IConfiguration) && !d.IsKeyedService)?.ImplementationInstance
            as IConfiguration;

    private static void AddOptionsAndKeyRing(
        IServiceCollection services,
        Action<RaskLiveOptions>? configure,
        Action<RaskServerOptions>? configureServer)
    {
        // Per-app live runtime options, bound from Rask:Live and then the callback — code wins over
        // appsettings, appsettings over the defaults (see RaskOptionsRegistration). The framework default for
        // DiffMode is LiveDiffMode.Auto, so a fresh `AddRask()` ships the diff codec out of the box.
        //
        // Nothing is READ here. A host registers IConfiguration through a factory, so the options are built on
        // first use, and every value that used to be copied out at this point is read from the built options
        // where it is needed: the session cap and diff mode by the LiveSessionStore factory below, PathBase and
        // MinifyScopedAssets by MapRask (they back the process-wide content-addressed asset registries, so they
        // stay statics). DiffMode is a per-host value carried on the LiveSessionStore (and handed to each
        // LiveSession), NOT a process-global static — so two hosts in one process, and parallel tests, each
        // render in their own mode instead of racing shared state.
        services.AddRaskOptions<RaskLiveOptions>("Rask:Live", static (section, o) => section.Bind(o), configure,
            validate: null);

        // The server-only WS / grace-period safety limits, bound from Rask:Server and then the callback, and
        // projected into a per-host RaskServerLimits singleton. The singleton — not a process-global static —
        // is the hot-path source of truth: the WS endpoint resolves it once per connection so concurrent hosts
        // each carry their own limits. An out-of-range value fails the host's start, naming the key.
        services.AddRaskOptions<RaskServerOptions>("Rask:Server", static (section, o) => section.Bind(o), configureServer,
            static o => o.Validate());
        services.TryAddSingleton(static sp => RaskServerLimits.From(sp.GetRequiredService<RaskServerOptions>()));

        // The in-page devtools, when this is a Debug build that carries Rask.DevTools. Found by name, so the
        // app writes nothing; inert without the package, folded away entirely in a trimmed Release publish.
        // Whether they switch ON is still the environment's call (Development only), made where they run.
        RaskDevToolsLoader.TryAttach(services);

        // Ask for Data Protection rather than assuming it. WebApplication.CreateBuilder does NOT register
        // it — it arrives only because something else pulled it in (antiforgery, cookie auth, session),
        // which an app with none of those does not have. The call is idempotent and additive, exactly as
        // ASP.NET's own components use it: an app that configures the key ring itself is configuring this
        // same instance.
        //
        // UNCONDITIONAL, and it has to come FIRST. AddDataProtection registers ASP.NET's own
        // DataProtectionOptionsSetup, which writes ApplicationDiscriminator without checking whether
        // anything already set it. Left until later — by a resume-less app whose AddAuthentication pulls
        // Data Protection in below this line — that setup lands after ours and quietly reverts the
        // discriminator to the content-root default, so the ring persists but two containers still derive
        // different keys from it. Registering here puts ASP.NET's setup ahead of ours, and its TryAdd makes
        // every later AddDataProtection a no-op for the ordering.
        services.AddDataProtection();

        // Put the key ring somewhere that outlives the container, when the host has such a place. Registered
        // unconditionally and AFTER AddDataProtection: it is inert on a host that never protects anything,
        // it overrides ASP.NET's discovered default, and an app configuring its own ring after AddRask still
        // wins, because options setups run in registration order. See RaskDataProtectionSetup for why an
        // ephemeral ring signs every user out on redeploy without logging anything.
        //
        // Through its own factory rather than by constructor activation: the host services it reads are
        // OPTIONAL. A container that is not a host — a test fixture, a benchmark harness — has no
        // IConfiguration, and activating this by constructor there threw the first time anything
        // materialised the options, a long way from the AddRask that caused it (#922).
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IConfigureOptions<KeyManagementOptions>, RaskDataProtectionSetup>(
                RaskDataProtectionSetup.Create));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IConfigureOptions<DataProtectionOptions>, RaskDataProtectionSetup>(
                RaskDataProtectionSetup.Create));
    }

    // What is this host's own, never the process's: another host in the process keeps its own.
    private static void AddHostState(IServiceCollection services)
    {
        // This host's path base and bundle minification (LiveOptions), named by MapRask.
        services.TryAddSingleton<HostLiveOptions>();
        // Where this host's work reports framework diagnostics: its own log (RaskServerDiagnostics.Install).
        services.TryAddSingleton<HostDiagnostics>();
        // The route table this host serves: the process's, unless the flow building it has one of its own (a test's).
        services.TryAddSingleton(RouteTable.ForHost());
        // And who hears which event in it, on the same terms.
        services.TryAddSingleton(EventTable.ForHost());
        // The queries of this host's open pages: a save in its database reads them again, and no other host's.
        services.TryAddSingleton(Rask.Core.Querying.LiveQueries.ForHost());
        if (services.Last(static d => d.ServiceType == typeof(Rask.Core.Querying.LiveQueryTable)).ImplementationInstance
            is Rask.Core.Querying.LiveQueryTable queries)
        {
            queries.IsLoose = false; // registered by the data layer before: this container has pages, and their saves are its own
        }

        // Which host this is: what its work publishes reaches its own live pages alone.
        services.TryAddSingleton<LiveHost>();
    }

    private static void AddSessionHosting(IServiceCollection services)
    {
        // The data channel: a page's calls over the same connection, in data mode (contributing/live-rendering.md).
        DataMode.DataChannelServices.AddDataChannel(services);

        // Rask's clock is the host's TimeProvider unless the app registered its own: one source of now (Clock.Now), so a
        // ticket's and a cookie's expiry, a session's stamps and a hibernation's age follow Clock.Fake as the batteries do.
        services.TryAddSingleton(Clock.TimeProvider);

        // Stop the hosted services CONCURRENTLY, inside a budget that fits under the deploy's SIGKILL.
        // Sequentially — .NET's default — each pillar's shutdown grace sums to 30s against a window that
        // closes at 20s, so whichever one stops last is killed mid-write, decided by the order of the
        // AddRaskX calls above. See RaskShutdownDefaults; override by configuring HostOptions after AddRask.
        //
        // Rask.Spa.Hosting registers the same pair from the same source-linked types, because its host
        // faces the same two failures. An app serving a SPA with the dashboard on calls both and gets one
        // setup per assembly — they compute identical values, so it is idempotent.
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IConfigureOptions<HostOptions>, RaskShutdownDefaults>());

        // Seals the record a client carries from one session to the next. Live only when the host has Data
        // Protection (WebApplication.CreateBuilder does; a hand-rolled host might not) AND resume is on —
        // absent either, a reconnect to an unknown session falls back to the reload it did before rather
        // than failing the host at startup. Note this is what makes a persisted key ring load-bearing: with
        // the default per-container ring, a record sealed before a redeploy cannot be opened after it —
        // which is what RaskDataProtectionSetup above is for.
        services.TryAddSingleton(static sp =>
        {
            var limits = sp.GetRequiredService<RaskServerLimits>();
            var provider = limits.SessionResume ? sp.GetService<IDataProtectionProvider>() : null;
            return new SessionResumeSupport(
                provider is null ? null : new SessionHandoffProtector(provider, limits.ResumeTokenLifetime));
        });

        // Metrics singleton (Meter "Rask.Server"). TryAdd so a host can pre-register its own.
        services.TryAddSingleton<RaskMetrics>();
        services.TryAddSingleton(CreateFormPosts);
        // Per-host shutdown state. Pure state with no dependencies, so the store can read it without a
        // construction cycle; RaskDrainService drives it.
        services.AddSingleton<RaskDrainCoordinator>();
        // Which Server-Sent Events stream each session is on, for the HTTP transport. Per host, never static.
        services.AddSingleton<StreamRegistry>();
        AddHostState(services);
        services.AddSingleton(CreateSessionStore);
        // Graceful shutdown for the live sessions: announce, settle in-flight handlers, close each socket
        // with a real handshake, dispose awaited. Registered unconditionally — a drain is not an opt-in.
        // The [Uninterruptible] calls the drain waits for: the ones this host's work makes (UninterruptibleCalls.Of). The
        // process's unless a host is handed its own — the process's also counts the calls no host's work makes.
        services.TryAddSingleton(UninterruptibleCalls.Process);
        services.AddHostedService<RaskDrainService>();
        // A hidden tab's session let go into the tab's resume record, and rebuilt from it when the tab is looked at
        // again. Nothing to set: on wherever resume is, with the values every host runs with.
        services.TryAddSingleton<SessionHibernationOptions>();
        services.TryAddSingleton(static sp => new SessionHibernation(
            sp.GetRequiredService<LiveSessionStore>(),
            sp.GetRequiredService<SessionHibernationOptions>(),
            sp.GetRequiredService<SessionResumeSupport>()));
        services.AddHostedService(static sp => new SessionHibernationService(
            sp.GetRequiredService<SessionHibernation>(), sp.GetService<TimeProvider>()));
    }

    private static LiveSessionStore CreateSessionStore(IServiceProvider sp)
    {
        // Session cap and diff mode are per-store instance values (not statics) so concurrent hosts and
        // tests don't clobber each other through global state.
        var live = sp.GetRequiredService<RaskLiveOptions>();
        var store = new LiveSessionStore(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetService<IHostApplicationLifetime>(),
            sp.GetService<RaskMetrics>())
        {
            MaxSessions = live.MaxSessions,
            DiffMode = live.DiffMode,
            // Assigned rather than passed: LiveSessionStore's constructor is public and
            // RaskDrainCoordinator is internal, and every directly-constructed test store keeps working
            // (it simply never drains).
            Drain = sp.GetRequiredService<RaskDrainCoordinator>(),
        };
        if (sp.GetService<ILoggerFactory>() is { } loggers)
        {
            store.Lifecycle = new SessionLifecycleLog(
                loggers.CreateLogger(SessionLifecycleLog.Category), () => store.Clock);
        }

        return store;
    }

    // The session's JS runtime is disposable, so an event's scope hands out a view of it that is not.
    private static readonly Dictionary<Type, Func<object, object>> SessionForwards = new()
    {
        [typeof(IJSRuntime)] = static runtime => new ForwardedJSRuntime((IJSRuntime)runtime),
    };

    private static void AddSessionServices(IServiceCollection services, AppCultureOptions? cultures)
    {
        services.AddSingleton<RaskLiveMarker>();

        // Each live event gets the app's scoped services fresh, as a request would (https://rask.sh/docs/callbacks/).
        EventScopeCatalog.Add(services);

        // Outside an event, a render and a job, a static call reaches the HTTP request in progress (Current.Service<T>()).
        RequestAmbient.Register(services);

        // Where Cached fragments are kept: the app's HybridCache when it has one, an in-process store otherwise.
        Caching.FragmentStoreRegistration.Register(services);

        // Whether THIS host runs in Development, asked by its renders, handlers and sessions — never a process-wide
        // flag, which the first host to start used to set for every host after it (#605's resolver, per host).
        services.TryAddSingleton(static sp => HostMode.For(sp.GetService<IHostEnvironment>()?.IsDevelopment()));
        // A route per session, carrying the host's URL languages from the start: the router, every generated link
        // and the guards then all read the address the same way (RaskCultureOptions.UrlPrefix).
        services.TryAddSingleton(static sp => new ServerUrlLanguages(sp.GetService<RaskCultureOptions>()));
        services.AddScoped(static sp => new RouteState { Languages = sp.GetRequiredService<ServerUrlLanguages>().Languages });
        services.AddScoped<Navigator>();
        services.AddScoped<PageVisibility>();
        services.AddScoped<ServerPageResponse>();
        services.AddScoped<IPageResponse>(sp => sp.GetRequiredService<ServerPageResponse>());
        // The declared state bag (https://rask.sh/docs/lifecycle/). Scoped = one per live session, like RouteState. A
        // session's component tree can't be serialized, so it can't be moved or saved; what an app names
        // here is what survives the session being rebuilt somewhere else.
        services.AddScoped<PersistentState>();
        services.AddScoped<IPersistentState>(sp => sp.GetRequiredService<PersistentState>());
        // Transient user messages / toasts (a flash-message pattern). Scoped = one queue per session, so a
        // message queued before a client-side NavigateTo survives the navigation and shows once on arrival.
        services.AddScoped<IToaster, Toaster>();
        // Who reads the page: their zone and address, one per session like RouteState (Reader).
        Http.ReaderSeen.Register(services);

        AddVisitorServices(services, cultures);
    }

    // `"Cultures": ["en", "hu"]` is the list itself — the same word as `c.Cultures` in code. The named settings sit
    // beside it (`Rask__Cultures__0=en`, `Rask__Cultures__UseCookie=false`), or the whole thing is written as an
    // object: `"Cultures": { "SupportedCultures": [...], "DefaultCulture": "hu" }`.
    // Read by hand rather than by the configuration binder, which cannot make a Culture: every tag is read as the
    // culture it names, so one CLDR has no culture of stops the start naming its key and value (`Rask:Cultures:1 is "xx"`).
    // Every tag is checked before any is kept, so a bad one leaves the options as they were.
    private static void BindCultures(IConfigurationSection section, RaskCultureOptions options)
    {
        var listed = Cultures(section);
        var supported = Cultures(section.GetSection(nameof(RaskCultureOptions.SupportedCultures)));
        var ui = Cultures(section.GetSection(nameof(RaskCultureOptions.SupportedUICultures)));
        var chosen = section.GetSection(nameof(RaskCultureOptions.DefaultCulture)) is { Value: { Length: > 0 } tag } defaultCulture
            ? ConfiguredCulture.Of(tag, defaultCulture.Path)
            : null;

        foreach (var culture in supported.Concat(listed))
        {
            options.SupportedCultures.Add(culture);
        }

        if (ui.Count > 0)
        {
            options.SupportedUICultures ??= [];
            foreach (var culture in ui)
            {
                options.SupportedUICultures.Add(culture);
            }
        }

        if (chosen is not null)
        {
            options.DefaultCulture = chosen;
        }

        options.UrlPrefix = section.GetValue(nameof(RaskCultureOptions.UrlPrefix), options.UrlPrefix);
        options.UseQueryString = section.GetValue(nameof(RaskCultureOptions.UseQueryString), options.UseQueryString);
        if (section[nameof(RaskCultureOptions.QueryKey)] is { } queryKey)
        {
            options.QueryKey = queryKey;
        }

        options.UseCookie = section.GetValue(nameof(RaskCultureOptions.UseCookie), options.UseCookie);
        if (section[nameof(RaskCultureOptions.CookieName)] is { } cookieName)
        {
            options.CookieName = cookieName;
        }

        options.CookieMaxAgeDays = section.GetValue(nameof(RaskCultureOptions.CookieMaxAgeDays), options.CookieMaxAgeDays);
        options.UseClientPreference = section.GetValue(nameof(RaskCultureOptions.UseClientPreference), options.UseClientPreference);

        static List<Culture> Cultures(IConfigurationSection list) =>
        [
            .. list.GetChildren()
                .Where(static e => int.TryParse(e.Key, NumberStyles.None, CultureInfo.InvariantCulture, out _)
                                   && !string.IsNullOrWhiteSpace(e.Value))
                .Select(static e => ConfiguredCulture.Of(e.Value, e.Path)),
        ];
    }

    private static void AddVisitorServices(IServiceCollection services, AppCultureOptions? cultures)
    {
        // Scoped: a DI scope on the server IS a live session, and so a visitor. Registered even when
        // the app configured nothing, because IRaskCulture is a host contract; without a configured
        // culture this is inert. Negotiating one from the request arrives in a later change.
        //
        // The options bind from Rask:Cultures and then configureCulture, registered HERE rather than inside
        // Core's AddRaskCulture: Core is shared with the browser, which has no configuration to bind. Core's
        // own TryAddSingleton of the options is then a no-op, and so is its IsEnabled switch — which is read
        // off the built options by MapRask instead, since nothing is built yet.
        //
        // The options the host uses are AddRask's, built once (AppCultureOptions): Rask:Cultures, then configureCulture —
        // run that once, never again here — then the clock their first language leaves. A host's own pre-registered
        // instance wins, as ever.
        if (cultures is not null)
        {
            services.TryAddSingleton(sp => cultures.Build(sp.GetService<IConfiguration>()));
        }

        services.AddRaskOptions<RaskCultureOptions>("Rask:Cultures", static (section, o) => BindCultures(section, o),
            configure: null, validate: null);
        // Before AddRaskCulture, whose remember-nothing fallback is a TryAdd: the cookie is written through
        // Rask.Web, which Core cannot see.
        services.TryAddScoped<IRaskCulturePersistence, Rask.Web.CookieCulturePersistence>();
        services.AddRaskCulture(configure: null, ServiceLifetime.Scoped);
        // Typed browser/device API wrappers — the transport-agnostic Core set, Scoped (one per WebSocket
        // session). Registered via the shared helper (RaskBrowserApis) so the interface → impl list lives in
        // one place instead of being duplicated across the Server and WASM hosts. TryAdd inside the helper
        // lets an app pre-register a better implementation and win. The wake lock and push are MDN's own from
        // Rask.Web (Navigator.WakeLock, PushManager through the service worker AddRaskPwa serves).
        // The remaining browser APIs are intentionally NOT registered on Server: they need transient user
        // activation, a live document/handle, or the installed-PWA instance the WebSocket round-trip loses,
        // so they are provided only by the WASM host (IShare and the rest of the WASM-only set — see
        // RaskWasmBrowserApis). Server can still reach the
        // activation-gated APIs declaratively via Trigger.Gesture — see https://rask.sh/docs/browser-apis/.
        services.AddCoreBrowserApis(ServiceLifetime.Scoped);
        AddSignInRelay(services);
        services.AddSingleton<IRaskRuntimeScript, ServerRuntimeScript>();
        services.AddSingleton<SessionUploadStore>();
        services.AddSingleton<SessionDownloadStore>();
        // Rask:Uploads. A host that registered its own RaskUploadOptions instance before AddRask still wins.
        services.AddRaskOptions<RaskUploadOptions>("Rask:Uploads", static (section, o) => section.Bind(o), configure: null,
            validate: null);
        services.AddScoped<RaskSessionContext>();
        services.AddScoped<IBrowserFileBackend, ServerFileBackend>();
        services.AddScoped<IDownloadSink, ServerDownloadSink>();

        services.AddScoped<SessionUserProvider>();
        services.AddScoped<IUserProvider>(sp => sp.GetRequiredService<SessionUserProvider>());
        services.AddAuthorization();

        // IJSRuntime compatibility. RaskJSRuntime + LiveSessionAccessor are scoped — one
        // pair per LiveSession DI scope. LiveSessionStore.Create sets accessor.Session
        // immediately after constructing the session, so any component that takes IJSRuntime
        // via ctor injection sees a runtime bound to the correct session. Self-binding via
        // GetRequiredService keeps a single instance shared between IJSRuntime resolution
        // and any direct RaskJSRuntime resolution (e.g. from the WS message handler when
        // dispatching dotNetInvoke / jsResult).
        services.AddScoped<LiveSessionAccessor>();
        services.AddScoped<RaskJSRuntime>();
        services.AddScoped<IJSRuntime>(sp => sp.GetRequiredService<RaskJSRuntime>());
    }

    /// <summary>
    ///     Maps the Rask live endpoints (root document, WebSocket dispatcher, scoped-asset, auth,
    ///     and upload/download routes) with <typeparamref name="TApp" /> as the root component, and
    ///     enables WebSockets. The root renders into <c>&lt;body&gt;</c> — Rask composes the document
    ///     around it (see <c>Component.Shell</c> / <c>HtmlLang</c> / <c>BodyClass</c>); a root that renders
    ///     the shell itself is RASK021.
    /// </summary>
    /// <typeparam name="TApp">The root <see cref="Component" /> rendered for every matched route.</typeparam>
    /// <param name="app">The web application to map endpoints on.</param>
    /// <param name="pattern">Catch-all route pattern Rask serves (default <c>/{**path}</c>).</param>
    /// <param name="pathBase">
    ///     Optional URL prefix so two Rask servers can share one origin behind a reverse proxy
    ///     (e.g. <c>/app1</c>). Overrides any path base set via <see cref="AddRask" />.
    /// </param>
    /// <returns>The same <paramref name="app" /> instance, for chaining.</returns>
    public static WebApplication MapRask<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
        this WebApplication app,
        string pattern = "/{**path}",
        string pathBase = "")
        where TApp : Component
    {
        PrepareHost(app);
        ((IEndpointRouteBuilder)app).MapRask<TApp>(pattern, pathBase);
        return app;
    }

    /// <summary>
    ///     Endpoint-routing overload of <see cref="MapRask{TApp}(WebApplication, string, string)" />: maps the
    ///     Rask live endpoints onto an existing <see cref="IEndpointRouteBuilder" /> without touching the
    ///     middleware pipeline (the caller is responsible for <c>UseWebSockets()</c>).
    /// </summary>
    /// <typeparam name="TApp">The root <see cref="Component" /> rendered for every matched route.</typeparam>
    /// <param name="endpoints">The endpoint route builder to map Rask routes on.</param>
    /// <param name="pattern">Catch-all route pattern Rask serves (default <c>/{**path}</c>).</param>
    /// <param name="pathBase">Optional URL prefix; see the <see cref="WebApplication" /> overload.</param>
    /// <returns>The same <paramref name="endpoints" /> instance, for chaining.</returns>
    public static IEndpointRouteBuilder MapRask<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
        this IEndpointRouteBuilder endpoints,
        string pattern = "/{**path}",
        string pathBase = "")
        where TApp : Component
    {
        AdoptHost(endpoints.ServiceProvider);

        var pathBaseNormalized = ApplyLiveOptions(endpoints, pathBase);
        if (endpoints.ServiceProvider.GetService<HostLiveOptions>() is { } host)
        {
            host.App = typeof(TApp).Assembly;
        }

        FileValueConfiguration.Bind(endpoints.ServiceProvider);

        // How a session's tree is built, captured once here because two call sites need it: the GET that
        // mints a session, and the WebSocket that rebuilds one from a resume record. Wrapping the App in an
        // implicit RootErrorBoundary means an uncaught render / lifecycle / event-handler exception
        // anywhere in the user's tree renders a styled fallback page instead of an HTTP 500. Declared in
        // this generic method so TApp's DynamicallyAccessedMembers annotation flows into the closure —
        // EnsureRuntimeMapped is deliberately non-generic (its double-map guard is per host, not per TApp).
        // A chain carries properties and DI services; the app instance is a runtime constructor argument,
        // and this is the root, so there is no parent render context whose GetOrCreate a chain would route
        // through. RASK014's reason to exist is absent here.
#pragma warning disable RASK014
        Func<IServiceProvider, Component> appFactory =
            sp => new RootErrorBoundary(ActivatorUtilities.CreateInstance<TApp>(sp))
            {
                // The document's defaults, on the App's own root only — a mounted app below keeps its own.
                Defaults = sp.GetService<RaskDocumentDefaults>(),
            };
#pragma warning restore RASK014

        MapPages(endpoints, appFactory, pathBaseNormalized, pattern);
        return endpoints;
    }

    private static void PrepareHost(WebApplication app)
    {
        AdoptHost(app.Services);

        var logger = app.Services.GetService<ILoggerFactory>()?.CreateLogger("Rask");
        if (logger is not null)
            Starting(logger, RaskVersion.Current);
        else
            Console.WriteLine($"Rask {RaskVersion.Current} (Server) starting");

        WarnOnTightShutdownLadder(app.Services, logger);

        // Outside Development, and once: RaskApp has already put it in front, with its error page.
        Errors.ProblemAnswers.Use(app);

        app.UseWebSockets();
    }

    // What a host tells Rask about itself, taken from its services so the endpoint-routing overload learns it
    // too. That overload has no WebApplication, and a host mapped through it used to stay unclaimed: its
    // diagnostics went to stderr instead of its log, and nothing gated on Development was ever on.
    private static void AdoptHost(IServiceProvider services)
    {
        // Route every framework diagnostic (Rask.Core + this host) into the application's logging
        // pipeline. No-ops when no ILoggerFactory is registered, leaving the stderr default in place.
        RaskServerDiagnostics.Install(services);

        if (services.GetService<IHostEnvironment>() is not { } environment)
        {
            return;
        }

        // Resolve this host's scoped-CSS minification default from its environment unless an explicit
        // true/false was already set (via AddRask or directly): minify outside Development, and keep it
        // readable + hot-reloadable in Development.
        LiveOptions.DefaultMinifyForHost(services, !environment.IsDevelopment());
    }

    /// <summary>
    ///     Maps only the applications mounted under their own prefix — the operator console at <c>/_rask</c>, the
    ///     devtools — for a host whose own UI is not a server-rendered root: <c>RaskApp.Serve()</c>, where a
    ///     WebAssembly client owns every other path through <c>MapRaskSpa</c>'s fallback.
    /// </summary>
    /// <remarks>
    ///     No host catch-all, which is the point: mapping one would take every path from the SPA fallback. With no
    ///     mount registered nothing is mapped at all, not even the live runtime: there is no server-rendered page
    ///     left for it to serve.
    /// </remarks>
    internal static WebApplication MapRaskMounts(this WebApplication app, string pathBase = "")
    {
        // Either way: the path base it settles is the one the storage and push routes mapped after this live under.
        var endpoints = (IEndpointRouteBuilder)app;
        var pathBaseNormalized = ApplyLiveOptions(endpoints, pathBase);
        FileValueConfiguration.Bind(endpoints.ServiceProvider);
        if (!app.Services.GetServices<RaskMountedApp>().Any())
        {
            return app;
        }

        PrepareHost(app);
        MapPages(endpoints, NoHostApp, pathBaseNormalized, hostPattern: null);
        return app;
    }

    // The root a mounts-only host builds for a path no mount covers. A GET never gets here: only the mounts'
    // own patterns are mapped, and each resolves to its mount. What can is a resume record or an HTTP-transport
    // request naming another path — forged or stale — and for that an empty root is the honest answer: this
    // host has no application of its own to render.
#pragma warning disable RASK014 // The root has no parent render context to construct it through.
    private static Component NoHostApp(IServiceProvider services) => new RootErrorBoundary(new Fragment());
#pragma warning restore RASK014

    // The runtime, the host's catch-all when there is one, and each mounted application's own pattern — shared by
    // MapRask and MapRaskMounts, which differ only in whether the host has a root of its own (hostPattern null).
    private static void MapPages(
        IEndpointRouteBuilder endpoints,
        Func<IServiceProvider, Component> appFactory,
        string pathBaseNormalized,
        string? hostPattern)
    {
        // Applications mounted under their own prefix — the operator console at /_rask is the one that
        // exists. Read from the container rather than named here, because Rask.Server cannot see the
        // packages that declare them and must not: it would drag EF and the batteries into a host that
        // wanted neither.
        var selector = new RaskRootSelector(
            appFactory,
            endpoints.ServiceProvider.GetServices<RaskMountedApp>().ToArray(),
            endpoints.ServiceProvider.GetService<IRaskServerDevTools>());
        var postHandler = (RequestDelegate)(httpContext => TakePostAsync(httpContext, selector, pathBaseNormalized));

        EnsureRuntimeMapped(endpoints, pathBaseNormalized, selector);
        endpoints.ServiceProvider.GetService<Printing.ServerPrintablePages>()?.Mount(selector, pathBaseNormalized);
        endpoints.ServiceProvider.GetService<RaskWarmUp>()?.Mount(selector, pathBaseNormalized);

        // Hoisted so the same handler can serve the host's catch-all AND each mounted application's
        // pattern. It already decides which application owns a request from the path, so mapping it more
        // than once adds a way in rather than a second behaviour.
        var pageHandler = (RequestDelegate)(httpContext => ServePageAsync(httpContext, selector, pathBaseNormalized));

        // Scope the catch-all SPA route under the prefix when set. The pattern
        // default ("/{**path}") is interpreted relative to the prefix root, so
        // a request to /sub/users/42 matches with that whole path, and
        // the handler strips the prefix before resolving against user routes
        // (which are registered as "/users/{id}").
        if (hostPattern is not null)
        {
            MapPage(endpoints, UnderPathBase(pathBaseNormalized, hostPattern), pageHandler, postHandler);
        }

        // A mounted application needs its own endpoint when the host's pattern does not reach it. The
        // default catch-all does, and ASP.NET prefers the more specific route either way, so this is
        // what makes the console work on a host whose own pattern is narrow — or that has none, like a
        // browser app's host (RaskApp.Serve), where the SPA fallback would otherwise swallow /_rask.
        foreach (var mountPattern in selector.Mounts.Select(mount => UnderPathBase(pathBaseNormalized, mount.Pattern)))
        {
            MapPage(endpoints, mountPattern, pageHandler, postHandler);
        }
    }

    // A page is asked for. What is sent to one came from a form whose page had no runtime, and is answered after every endpoint of the app's own. Its antiforgery is
    // the post's own (TakePostAsync): where it comes from, and the sealed field of the form.
    private static void MapPage(IEndpointRouteBuilder endpoints, string pattern, RequestDelegate page, RequestDelegate post)
    {
        endpoints.MapGet(pattern, page);
        endpoints.MapPost(pattern, post).WithOrder(int.MaxValue).DisableAntiforgery();
    }

    private static string ApplyLiveOptions(IEndpointRouteBuilder endpoints, string pathBase)
    {
        // Normalize once and stash on the static accessor so all downstream URL
        // emission (head asset links, runtime <script> src, download URLs) reads
        // the same prefix. A non-empty value also scopes every Map call below
        // under the prefix so two Rask servers can live side-by-side on one
        // origin behind a reverse proxy.
        //
        // The built options carry the process-wide statics, applied here because this is the first point the
        // options exist — AddRask only registered them. An explicit pathBase argument wins; without one, the
        // configured Rask:Live:PathBase does (an omitted argument used to reset a configured prefix to the root).
        var liveOptions = endpoints.ServiceProvider.GetService<RaskLiveOptions>();

        var cultures = endpoints.ServiceProvider.GetService<RaskCultureOptions>();
        RaskCulture.StartApp(cultures);

        if (cultures is { SupportedCultures.Count: > 0 })
        {
            RaskCulture.IsEnabled = true;

            // Worked out now, so a route URL knows to look for a session's languages before the first request.
            _ = endpoints.ServiceProvider.GetService<ServerUrlLanguages>();
        }

        var pathBaseNormalized = RaskPath.Normalize(pathBase.Length > 0 ? pathBase : liveOptions?.PathBase ?? "");
        // This host's own: another host in the process keeps its own, and the process's stays the WASM/standalone one.
        LiveOptions.UseForHost(endpoints.ServiceProvider, pathBaseNormalized, liveOptions?.MinifyScopedAssets);
        return pathBaseNormalized;
    }

    // The route table says whether this path fell through to the not-found page; it does
    // NOT say whether the user will see it. An app whose root renders directly still
    // resolves — the fallback is always registered — but mounts no Router, so the chain is
    // never rendered and the URL is incidental. Confirmed against the render below.
    // Which application owns this path decides BOTH the table it resolves against and the root
    // built for it. Answered together, because a root rendered against another application's
    // routes resolves perfectly and shows the wrong thing.
    internal static async Task ServePageAsync(
        HttpContext httpContext, RaskRootSelector selector, string pathBaseNormalized, Action<LiveSession>? opened = null)
    {
        if (await OpenPageAsync(httpContext, selector, pathBaseNormalized, IsOpenedInABrowser(httpContext.Request), opened).ConfigureAwait(false) is var (session, render))
        {
            await AnswerAsync(
                httpContext, httpContext.RequestServices.GetRequiredService<LiveSessionStore>(), session, render,
                httpContext.RequestServices.GetRequiredService<RaskServerLimits>()).ConfigureAwait(false);
        }
    }

    // The page at the request's address, opened for its reader and drawn; null when the request was answered with something else: the way to sign in, another
    // language's address, a host that is full.
    private static async Task<(LiveSession Session, Prerender.PageRenderResult Render)?> OpenPageAsync(
        HttpContext httpContext, RaskRootSelector selector, string pathBaseNormalized, bool isFollowed, Action<LiveSession>? opened = null)
    {
        var store = httpContext.RequestServices.GetRequiredService<LiveSessionStore>();
        var limits = httpContext.RequestServices.GetRequiredService<RaskServerLimits>();
        var path = StripPathBase(httpContext.Request.Path.Value ?? "/", pathBaseNormalized);
        var user = httpContext.User ?? new ClaimsPrincipal(new ClaimsIdentity());
        // The address keeps its language prefix; the routes are matched without it (RaskCultureOptions.UrlPrefix).
        var languages = httpContext.RequestServices.GetRequiredService<ServerUrlLanguages>();

        if (await SentToSignInAsync(httpContext, path, user, pathBaseNormalized, selector).ConfigureAwait(false))
        {
            return null;
        }

        var appFactoryForPath = selector.FactoryFor(path);
        var matched = RouteResolver.TryResolve(selector.RoutesFor(path), languages.RoutePathOf(path), out var chain, out var isNotFound);
        var notFoundPage = isNotFound && matched && chain.Count > 0 ? chain[^1] : null;

        var (proceeds, forbidden) = matched
            ? await AuthorizeRouteAsync(httpContext, chain, user, pathBaseNormalized, languages, path, selector).ConfigureAwait(false)
            : (true, null);
        if (!proceeds)
        {
            return null;
        }

        if (RefusedPanel(httpContext, path)
            || SentToLanguageRoot(httpContext, path, languages.Languages, pathBaseNormalized, out var culture))
        {
            return null;
        }

        // Session-cap backstop (RaskLiveOptions.MaxSessions). TryCreate reserves a slot atomically and returns null when
        // over cap, rejecting BEFORE the component tree is built so untrusted GET traffic can't exhaust memory (and a
        // concurrent burst can't race past the cap). After the guards, so their redirects (no session) still work.
        var session = store.TryCreate(appFactoryForPath);
        if (session is null)
        {
            await RefuseAtCapacityAsync(httpContext, store).ConfigureAwait(false);
            return null;
        }

        opened?.Invoke(session); // the warm-up's (RaskWarmUp), which removes it once the page is written
        BindToApplication(session, selector, path);

        // Render the GET shell and seed both baselines: the dedup baseline so a no-op click after
        // hello dedups against the HTML the browser already has (mirroring WASM's InitialRenderAsync /
        // `_lastAppliedHtml`), AND the diff-codec frame baseline so the FIRST interactive WS render
        // ships a diff instead of the whole document. See LiveSession.RenderInitialRoot. The render —
        // and every decision it ends in — is PageRender's, so anything else that renders a page
        // reaches the answer this request does.
        var render = await Prerender.PageRender
            .RenderAsync(
                session,
                new Prerender.PageRenderInput(path, AdaptQuery(httpContext.Request.Query), user, culture, chain, notFoundPage, forbidden,
                    IsFollowed: isFollowed, ForPost: HttpMethods.IsPost(httpContext.Request.Method)),
                limits,
                CancellationToken.None)
            .ConfigureAwait(false);

        return (session, render);
    }

    // The redirect the page asked for, or the page itself.
    private static async Task AnswerAsync(
        HttpContext httpContext,
        LiveSessionStore store,
        LiveSession session,
        Prerender.PageRenderResult render,
        RaskServerLimits limits)
    {
        if (render.Kind == Prerender.PageRenderKind.Redirect)
        {
            Redirect(httpContext, store, session, render);
            return;
        }

        await WritePageAsync(httpContext, session, render, limits).ConfigureAwait(false);

        // Schedule cleanup in case no WS ever connects for this session.
        // Browsers / probes can hit the catch-all for resources that don't
        // need a live session (favicon.ico, robots.txt, scanner traffic) —
        // without this guard those sessions stay in the store forever.
        // Uses the SHORT unconnected grace: the runtime connects within ~1s, so a session
        // that never sends `hello` is almost certainly a probe / abandoned load and should
        // not pin a DI scope + tree for the full 30s reconnect window. A real hello cancels
        // this removal (LiveSessionStore.Get) and DetachSocket later re-arms the full grace.
        store.ScheduleRemoval(session.Id, limits.UnconnectedSessionGracePeriod, SessionRemoval.Unconnected);
    }

    // The devtools' own pages decide per request who may open them: Development, this machine, the token the
    // inspected page was rendered with, and that session's owner. Asked after the app's authorization and before
    // a session is reserved, so a refused request costs nothing.
    private static bool RefusedPanel(HttpContext httpContext, string path)
    {
        if (httpContext.RequestServices.GetService<IRaskServerDevTools>()?.RefusePanel(httpContext, path) is not { } refusal)
        {
            return false;
        }

        httpContext.Response.StatusCode = refusal;
        return true;
    }

    // Asks the route's authorization; Proceeds is false when the request was answered with a challenge, or with the
    // 302 a [Guest] page answers a signed-in reader. A signed-in person the route forbids is still answered with the
    // app: its layouts, and the forbidden sentence in place of the page they may not open (Forbidden), as a 403.
    // The 302 keeps the language of the address asked for: a [Guest] page on /de/... sends on to its Then in German.
    private static async Task<(bool Proceeds, Type? Forbidden)> AuthorizeRouteAsync(
        HttpContext httpContext, IReadOnlyList<Type> chain, ClaimsPrincipal user, string pathBase,
        ServerUrlLanguages languages, string path, RaskRootSelector selector)
    {
        var authResult = await RouteAuthorizationGuard
            .Evaluate(httpContext.RequestServices, chain, user)
            .ConfigureAwait(false);

        switch (authResult.Outcome)
        {
            case RouteAuthorizationOutcome.Challenge:
                await ChallengeAsync(httpContext, authResult.AuthenticationScheme, pathBase, languages, path, selector).ConfigureAwait(false);
                return (false, null);
            case RouteAuthorizationOutcome.Forbid:
                return (true, authResult.FailedOnPage);
            case RouteAuthorizationOutcome.Redirect:
                httpContext.Response.StatusCode = StatusCodes.Status302Found;
                httpContext.Response.Headers.Location = pathBase + languages.Keep(path, LocalUrl.Sanitize(authResult.RedirectTo));
                httpContext.Response.Headers.CacheControl = "no-store";
                return (false, null);
            default:
                return (true, null);
        }
    }

    private static async Task RefuseAtCapacityAsync(HttpContext httpContext, LiveSessionStore store)
    {
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        // Both refusals are 503, but they mean different things to whatever is retrying. A
        // draining host is being replaced right now and its stand-in is already up, so a second
        // is the honest hint; a host at capacity needs longer than that to free a slot. No-store
        // on the drain path so a shared cache can never pin this page after the swap.
        if (store.IsDraining)
        {
            httpContext.Response.Headers.RetryAfter = "1";
            httpContext.Response.Headers.CacheControl = "no-store";
            await httpContext.Response.WriteAsync("Server is shutting down; please retry shortly.", httpContext.RequestAborted)
                .ConfigureAwait(false);
            return;
        }

        httpContext.Response.Headers.RetryAfter = "5";
        await httpContext.Response.WriteAsync("Server is at session capacity; please retry shortly.", httpContext.RequestAborted)
            .ConfigureAwait(false);
    }

    // The visitor's language, negotiated from the request and remembered on the response here,
    // because this handler is what holds a response. It reaches the session inside the render
    // below, alongside the identity and the route and BEFORE the first wave — so the page is built
    // in their language rather than rendered in the default and corrected in a frame they would see.
    //
    // Under URL languages the address decides instead (UrlCulture.Arrive): the signals are asked only at the bare
    // root, and a visitor they place in another language is sent on to its root (sendTo) rather than served there.
    private static CultureNegotiation? NegotiateCulture(
        HttpContext httpContext, string path, UrlLanguages? languages, out string? sendTo)
    {
        sendTo = null;
        if (!ServerCultureNegotiation.TryNegotiate(httpContext.Request, httpContext.RequestServices, out var negotiated))
        {
            return null;
        }

        var options = httpContext.RequestServices.GetRequiredService<RaskCultureOptions>();
        ServerCultureNegotiation.Persist(httpContext.Response, negotiated, options);
        if (languages is null)
        {
            return negotiated;
        }

        var signals = negotiated;
        (negotiated, sendTo) = UrlCulture.Arrive(path, languages, options, () => signals);
        return negotiated;
    }

    // Negotiates the visitor's language, and answers whether the request was sent on instead: a first visit to the
    // bare root whose signals place it in another language goes to that language's root, the query kept. Never
    // cacheable — where it leads depends on the visitor's cookie and browser.
    private static bool SentToLanguageRoot(
        HttpContext httpContext, string path, UrlLanguages? languages, string pathBase, out CultureNegotiation? culture)
    {
        culture = NegotiateCulture(httpContext, path, languages, out var sendTo);
        if (sendTo is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status302Found;
        httpContext.Response.Headers.Location = pathBase + sendTo + httpContext.Request.QueryString.Value;
        httpContext.Response.Headers.CacheControl = "no-store";
        return true;
    }

    // A page that navigated during its own render is telling us the user belongs somewhere
    // else. Answering 302 costs one response instead of a whole page the client immediately
    // navigates away from — and unlike a client-side hop, a crawler and a cache both
    // understand it. The session goes too: nothing will ever connect to this page.
    private static void Redirect(
        HttpContext httpContext, LiveSessionStore store, LiveSession session, Prerender.PageRenderResult render)
    {
        store.Remove(session.Id, SessionRemoval.Redirected);
        httpContext.Response.StatusCode = StatusCodes.Status302Found;
        httpContext.Response.Headers.Location = render.RedirectLocation;
        // Never cacheable. A redirect computed from runtime state — a flag, a tenant, an
        // experiment — that a browser pinned would be unrecoverable without changing the URL.
        httpContext.Response.Headers.CacheControl = "no-store";
    }

    // What the first response adds to the rendered page before it leaves: the scripts and words it needs at once, its
    // other languages, and what the tab remembers about it.
    private static string StampPage(HttpContext httpContext, LiveSession session, Prerender.PageRenderResult render)
    {
        // A page that arrives asking for a behaviour hook gets the hooks' script in the same response, so they
        // run straight after the runtime rather than a round trip later (HookBundleTag).
        var html = HookBundleTag.AddTo(WithAnswer(render), LiveOptions.PathBase, HookUrls.Value);

        // The reconnect overlay's words in the page's language, once, with the first response (ConnectionTexts).
        html = ConnectionTexts.AddTo(html, httpContext.RequestServices);
        using (RaskCultureScope.PushFrom(httpContext.RequestServices))
        {
            html = EarlyMarks.AddWhereAnAppWrites(WithFormFields(httpContext, session, render, html, RaskStrings.Get(RaskString.SentTooEarly, EarlySubmit.English)));
        }

        // A page with a URL per language names its others in its head, for a crawler (RaskCultureOptions.UrlPrefix).
        if (render.StatusCode == StatusCodes.Status200OK)
        {
            html = httpContext.RequestServices.GetRequiredService<ServerUrlLanguages>()
                .AddAlternates(html, session.Services, httpContext.Request);
        }

        // Rendered for somebody: the tab remembers, so that losing them later sends it to the sign-in page.
        if (session.Users.IsSignedIn)
        {
            html = LivePayload.InjectSignedInAttr(html);
        }

        // What rebuilds this page if its session is gone before the browser connects (a starved tab past the
        // unconnected grace): sealed, bound to this session and its reader, and only where resume is on.
        if (session.FirstPageResumeToken() is { } resumeToken)
        {
            html = LivePayload.InjectResumeAttr(html, resumeToken);
        }

        return html;
    }

    private static Task WritePageAsync(HttpContext httpContext, LiveSession session, Prerender.PageRenderResult render, RaskServerLimits limits) =>
        WritePageAsync(httpContext, session.Id, render.StatusCode, StampPage(httpContext, session, render), limits);

    private static async Task WritePageAsync(HttpContext httpContext, string sessionId, int status, string html, RaskServerLimits limits)
    {
        // data-rask-dev is the client-side gate for every dev-only frame. Resolved per request
        // from the same predicate that decides whether to subscribe at all, so the two can't
        // disagree; in production it is never emitted and those branches stay unreachable.
        var dev = IsDevHotReloadEnabled(httpContext.RequestServices);
        // The devtools host script and the panel it frames, when AddRask attached the devtools and they switched on
        // (Development).
        var devTools = httpContext.RequestServices.GetService<IRaskServerDevTools>()?.PageTag(httpContext, sessionId);
        httpContext.Response.ContentType = "text/html; charset=utf-8";
        ApplyPageSecurityHeaders(httpContext.Response.Headers);
        // A page that crashed is not a 200, a page may set its own status, and the not-found page
        // answers 404 once it was actually mounted — PageStatus.Of says why each wins where it
        // does (#607). The body is unchanged whatever the status, and a live session still attaches,
        // so "Try again", the reload button and navigation off a missing page all keep working.
        if (status != StatusCodes.Status200OK)
        {
            httpContext.Response.StatusCode = status;
        }

        // The shell embeds the session id (data-rask-root), which is the de-facto bearer
        // for the WS / upload / download endpoints. Forbid any shared-proxy / bfcache /
        // history caching so an authenticated user's session id can't be persisted and
        // replayed by another principal.
        httpContext.Response.Headers.CacheControl = ShellCachePolicy.CacheControl;
        httpContext.Response.Headers.Pragma = ShellCachePolicy.Pragma;

        // Outside development the session id is the only thing stamped onto the render, and that goes
        // straight to UTF-8; the development attributes are composed as a string first.
        if (!dev && devTools is null)
        {
            await PageCompression.WriteLiveAsync(httpContext, html, sessionId, limits.CompressPageHtml)
                .ConfigureAwait(false);
            return;
        }

        var content = Prerender.PageDocument.Live(html, sessionId, dev, devTools);
        await PageCompression.WriteAsync(httpContext, content, limits.CompressPageHtml).ConfigureAwait(false);
    }

    /// <summary>
    ///     Warns when the shutdown drain cannot fit inside the host's own shutdown budget. A warning and
    ///     not a throw: <c>Validate</c> throws for values that are <em>invalid</em>, whereas a tight
    ///     ladder is merely suboptimal, and refusing to start a production app over it would be a far
    ///     worse failure than the degraded shutdown it is warning about.
    /// </summary>
    private static void WarnOnTightShutdownLadder(IServiceProvider services, ILogger? logger)
    {
        if (logger is null || services.GetService<RaskServerLimits>() is not { } limits)
        {
            return;
        }

        var drain = limits.ShutdownDrainTimeout;
        if (drain <= TimeSpan.Zero || services.GetService<IOptions<HostOptions>>()?.Value is not { } host)
        {
            return;
        }

        if (host.ShutdownTimeout > drain)
        {
            return;
        }

        TightShutdownLadder(logger, drain, host.ShutdownTimeout);
    }

    private static string UnderPathBase(string pathBase, string pattern)
    {
        if (pathBase.Length == 0)
        {
            return pattern;
        }

        return pattern.StartsWith('/') ? pathBase + pattern : pathBase + "/" + pattern;
    }

    // Strip the configured PathBase from a request path so RouteResolver and
    // RouteState see user-space paths (e.g. "/users/42") rather than mount-
    // scoped paths (e.g. "/sub/users/42"). Round-trips back into client-side
    // URLs via rask.js's prependBase() before they reach the History API.
    private static string StripPathBase(string path, string pathBase)
    {
        if (pathBase.Length == 0 || string.IsNullOrEmpty(path))
        {
            return string.IsNullOrEmpty(path) ? "/" : path;
        }

        if (path.Length == pathBase.Length && path.Equals(pathBase, StringComparison.Ordinal))
        {
            return "/";
        }

        if (path.Length > pathBase.Length
            && path[pathBase.Length] == '/'
            && path.StartsWith(pathBase, StringComparison.Ordinal))
        {
            return path[pathBase.Length..];
        }

        return path;
    }

    // The way back is the page asked for — or, when that is the sign-in page, the way back it already carries — so a
    // challenge of the sign-in page itself sends the same address each time instead of a longer one (ChallengeReturnUrl).
    private static async Task ChallengeAsync(
        HttpContext ctx, string? scheme, string pathBase, ServerUrlLanguages languages, string path, RaskRootSelector selector)
    {
        var signIn = await SignInPlace.FindAsync(ctx.RequestServices, selector.TableFor, pathBase).ConfigureAwait(false);
        var properties = new AuthenticationProperties
        {
            RedirectUri = pathBase + ChallengeReturnUrl.For(path + ctx.Request.QueryString.Value, signIn.Path, languages.RoutePathOf),
        };
        await (scheme is null ? ctx.ChallengeAsync(properties) : ctx.ChallengeAsync(scheme, properties)).ConfigureAwait(false);
    }


    private static QueryCollection AdaptQuery(IQueryCollection source)
    {
        if (source.Count == 0)
        {
            return QueryCollection.Empty;
        }

        var dict = new Dictionary<string, StringValues>(source.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in source)
        {
            dict[kv.Key] = kv.Value;
        }

        return new QueryCollection(dict);
    }

    private static void EnsureRuntimeMapped(
        IEndpointRouteBuilder endpoints, string pathBase, RaskRootSelector selector)
    {
        var marker = endpoints.ServiceProvider.GetRequiredService<RaskLiveMarker>();
        if (marker.RuntimeMapped)
        {
            return;
        }

        marker.RuntimeMapped = true;
        WarnWhenNothingRevalidates(endpoints.ServiceProvider);

        // Registered as a RequestDelegate (services resolved from ctx.RequestServices) rather than a
        // minimal-API Delegate, so it does NOT go through RequestDelegateFactory — which is
        // RequiresDynamicCode and, for a library-registered endpoint (not covered by the app's Request
        // Delegate Generator), crashes at startup under NativeAOT. See the other framework endpoints below.
        endpoints.Map(pathBase + WebSocketPath, (RequestDelegate)(ctx => AcceptSocketAsync(ctx, selector)));

        MapHttpTransport(endpoints, pathBase, selector);

        endpoints.MapGet(pathBase + RuntimePath, (RequestDelegate)Runtime.Value.Serve);
        foreach (var (path, script) in Hooks.Value)
        {
            endpoints.MapGet(pathBase + path, (RequestDelegate)script.Serve);
        }

        // The in-page devtools' own endpoints, when AddRask attached them (a Debug build carrying
        // Rask.DevTools). Here, beside the runtime they extend, so they are mapped once per app too.
        endpoints.ServiceProvider.GetService<IRaskServerDevTools>()?.MapEndpoints(endpoints, pathBase);

        MapPwa(endpoints, pathBase);
        MapScopedAssets(endpoints, pathBase);
        MapSessionEndpoints(endpoints, pathBase);

        var sessionStore = endpoints.ServiceProvider.GetRequiredService<LiveSessionStore>();
        SubscribeAssetChangedDebounced(sessionStore);
        SubscribeHotReloadApplied(sessionStore, endpoints.ServiceProvider);
    }

    private static async Task AcceptSocketAsync(HttpContext ctx, RaskRootSelector selector)
    {
        var store = ctx.RequestServices.GetRequiredService<LiveSessionStore>();
        // Resolve the per-host safety limits once per connection (not per frame) — the receive
        // loop reads them via instance fields on the hot path.
        var limits = ctx.RequestServices.GetRequiredService<RaskServerLimits>();

        if (!ctx.WebSockets.IsWebSocketRequest)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // Cross-Site WebSocket Hijacking guard. The upgrade carries the user's auth
        // cookie, and CORS does not apply to WebSocket handshakes, so a page on another
        // origin could otherwise open an authenticated socket. Driving a session also
        // needs the unguessable sessionId (delivered in the page HTML, unreadable
        // cross-origin), but rejecting a mismatched Origin is the standard belt-and-
        // suspenders. Reuses the same host-only same-origin check as the redeem endpoint
        // (see IsSameOrigin) — non-browser clients omit Origin and are allowed.
        if (!IsSameOrigin(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var wsUser = ctx.User ?? new ClaimsPrincipal(new ClaimsIdentity());
        // permessage-deflate negotiation: the browser advertises the extension in the
        // upgrade request and we accept it. Render payloads are HTML-heavy and
        // compress ~10x. The "Dangerous" prefix in the property name warns about
        // CRIME/BREACH-style scenarios with attacker-controlled plaintext interleaved
        // with secrets on the same channel — not the situation here (per-session WS
        // frames carry the user's own rendered view, no cross-origin mixing).
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(
            new WebSocketAcceptContext { DangerousEnableCompression = true }).ConfigureAwait(false);
        // The socket's lifetime hangs off the drain's HARD deadline, not off ApplicationStopping.
        // This one substitution is what makes a graceful shutdown possible at all: this token
        // becomes LiveSession._socketCt, so while it was ApplicationStopping every send — the
        // shutdown announcement included — threw the instant SIGTERM landed, and every in-flight
        // handler was cancelled before it could finish. Now it trips only when the drain budget
        // is spent, which is also when the ws.Abort() registered below becomes the right answer.
        var drain = ctx.RequestServices.GetRequiredService<RaskDrainCoordinator>();
        using var socketScope = drain.TrackSocket();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            ctx.RequestAborted, drain.HardStopping);
        var resume = ctx.RequestServices.GetRequiredService<SessionResumeSupport>();

        // Negotiated here, from the upgrade request, because that is the last point at which its
        // headers and cookies exist. It is only USED if this socket ends up rebuilding a session
        // (the resume path), which happens in a fresh DI scope much later.
        ServerCultureNegotiation.TryNegotiate(ctx.Request, ctx.RequestServices, out var wsCulture);

        await RunSocketLoop(ws, store, limits, wsUser, resume, selector, linked.Token,
            drain.HardStopping, wsCulture, Http.ReaderSeen.Of(ctx), ctx.Request).ConfigureAwait(false);
    }

    private static void MapPwa(IEndpointRouteBuilder endpoints, string pathBase)
    {
        // PWA endpoints — wired only when AddRaskPwa registered a manifest (off by default). The manifest
        // JSON is rooted at pathBase here (a manifest's members resolve relative to the manifest's own URL,
        // so relative start_url/scope/icons must be made absolute or they'd resolve under /rask/). The SW
        // is served at the app root for full control scope; it handles Web Push and an offline fallback.
        if (endpoints.ServiceProvider.GetService<RaskPwaState>() is { } pwa)
        {
            var manifestJson = pwa.Manifest.ToJson(pathBase);
            endpoints.MapGet(pathBase + ManifestPath, (RequestDelegate)(ctx =>
                Results.Text(manifestJson, "application/manifest+json; charset=utf-8").ExecuteAsync(ctx)));

            var serviceWorker = LoadEmbeddedServiceWorker();
            endpoints.MapGet(pathBase + ServiceWorkerPath, (RequestDelegate)(ctx =>
                Results.Text(serviceWorker, "text/javascript; charset=utf-8").ExecuteAsync(ctx)));
        }
    }

    private static void MapScopedAssets(IEndpointRouteBuilder endpoints, string pathBase)
    {
        // Per-component content-addressed asset endpoint. URL is immutable (hash is a
        // SHA-256 prefix of the bytes), so `Cache-Control: immutable` is safe and the
        // browser may reuse the cached entry for the configured `max-age` without
        // revalidating. Range/ETag/HEAD semantics come from Results.Bytes; OPTIONS is
        // handled by routing (405 falls through to ASP.NET's default for non-matching
        // methods). Marked `.AllowAnonymous()` so a host with a fallback authorization
        // policy still serves assets — content-addressed URLs carry no PII, and an unknown
        // hash returns 404 instead of leaking the registered set.
        // Mapped at most once per app. Two chains in one app (MapRask under two prefixes) would each map
        // this route, and two endpoints with an identical template and precedence are accepted at startup
        // and then throw AmbiguousMatchException on the first request for a scoped stylesheet — an app
        // that boots clean and serves an unstyled 500. Skipping when it is already mapped costs nothing.
        if (!IsEndpointMapped(endpoints, pathBase + "/_rask/a/{hash}.css"))
        {
            endpoints.MapMethods(pathBase + "/_rask/a/{hash}.css", _assetMethods,
                    static ctx => ServeAssetAsync(ctx, AssetKind.Css))
                .AllowAnonymous();
            endpoints.MapMethods(pathBase + "/_rask/a/{hash}.js", _assetMethods,
                    static ctx => ServeAssetAsync(ctx, AssetKind.Js))
                .AllowAnonymous();
            endpoints.MapMethods(pathBase + "/_rask/a/{hash}.js.map", _assetMethods, ServeSourceMapAsync)
                .AllowAnonymous();
        }
    }

    private static void MapSessionEndpoints(IEndpointRouteBuilder endpoints, string pathBase)
    {
        endpoints.MapPost(pathBase + "/_rask/auth/redeem", (RequestDelegate)(ctx =>
                RedeemAuthTicketAsync(ctx, ctx.RequestServices.GetRequiredService<IAuthTicketStore>())))
            .DisableAntiforgery();

        // The session id rides the Rask-Session header, never the path, as the HTTP fallback's does. The {sessionId}
        // routes are what a tab opened before the header still asks; they go after one release.
        foreach (var suffix in (string[])["", BeforeHeader])
        {
            endpoints.MapGet(pathBase + WhoPath + suffix, (RequestDelegate)WhoAsync);

            endpoints.MapPost(pathBase + UploadPath + suffix, (RequestDelegate)(ctx =>
                    HandleUploadAsync(ctx,
                        NamedSession(ctx),
                        ctx.RequestServices.GetRequiredService<LiveSessionStore>(),
                        ctx.RequestServices.GetRequiredService<SessionUploadStore>(),
                        ctx.RequestServices.GetRequiredService<RaskUploadOptions>())))
                .DisableAntiforgery();
        }

        // A download is navigated to by the browser, which can send no header: its URL carries the one-shot token
        // alone, and the token knows its session. The {sessionId}/{token} route answers a page rendered before.
        endpoints.MapGet(pathBase + DownloadPath + "/{token}", (RequestDelegate)(ctx =>
        {
            var downloads = ctx.RequestServices.GetRequiredService<SessionDownloadStore>();
            var token = (string)ctx.Request.RouteValues["token"]!;
            return HandleDownloadAsync(ctx, downloads.SessionOf(token), token,
                ctx.RequestServices.GetRequiredService<LiveSessionStore>(), downloads);
        }));
        endpoints.MapGet(pathBase + DownloadPath + BeforeHeader + "/{token}", (RequestDelegate)(ctx =>
            HandleDownloadAsync(ctx,
                (string)ctx.Request.RouteValues["sessionId"]!,
                (string)ctx.Request.RouteValues["token"]!,
                ctx.RequestServices.GetRequiredService<LiveSessionStore>(),
                ctx.RequestServices.GetRequiredService<SessionDownloadStore>())));
    }

    /// <summary>
    ///     Whether the dev-only hot-reload channel is live. Both halves must hold: the process is
    ///     running under <c>dotnet watch</c> (the feature switch is constant-folded to false in a
    ///     normal or published run), and the host is in Development. Production therefore never even
    ///     subscribes, let alone sends.
    /// </summary>
    internal static bool IsDevHotReloadEnabled(IServiceProvider services) =>
        MetadataUpdater.IsSupported &&
        services.GetService<IHostEnvironment>()?.IsDevelopment() == true;

    private static void SubscribeHotReloadApplied(LiveSessionStore sessionStore, IServiceProvider services)
    {
        if (!IsDevHotReloadEnabled(services))
        {
            return;
        }

        RaskHotReload.Applied += (_, _) =>
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await sessionStore.Broadcast(LivePayload.HotReloadAppliedFrame).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    RaskDiagnostics.Report(
                        RaskLogLevel.Warning, "Rask.HotReload",
                        "Rask: hot-reload applied broadcast failed", ex);
                }
            });
        };
    }

    private static void SubscribeAssetChangedDebounced(LiveSessionStore sessionStore)
    {
        ScopedAssetRegistry.AssetChanged += new ScopedAssetRepaint(sessionStore).OnAssetChanged;
    }

    // Parse an inbound WS frame, returning null on malformed JSON instead of throwing.
    // Keeps the receive loop alive across a single bad frame (see call site).
    private static JsonDocument? SafeParse(ReadOnlyMemory<byte> payload)
    {
        try
        {
            return JsonDocument.Parse(payload);
        }
        catch (JsonException ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Warning, "Rask.Live", "Rask Live: dropped malformed WS frame", ex);
            return null;
        }
    }

    /// <summary>
    ///     The live protocol over plain HTTP: a Server-Sent Events stream down, POSTs up.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Always mapped, never configured. A WebSocket is what a browser gets when one opens; a network that
    ///         blocks the upgrade — a corporate proxy, some captive portals — would otherwise leave every page
    ///         dead, and a page that cannot connect is not a page. The client decides which one it is on and
    ///         remembers the answer for the tab.
    ///     </para>
    ///     <para>
    ///         The guards are the socket's, applied per request rather than once per connection, because an HTTP
    ///         request carries no upgrade to have checked earlier: the host-only Origin check, the browser's own
    ///         <c>Sec-Fetch-Site</c>, and <c>SameSessionUser</c> on every POST.
    ///     </para>
    /// </remarks>
    private static void MapHttpTransport(IEndpointRouteBuilder endpoints, string pathBase, RaskRootSelector selector)
    {
        foreach (var suffix in (string[])["", BeforeHeader])
        {
            // The stream. One per tab, held open for the life of the page.
            endpoints.MapGet(pathBase + StreamPath + suffix, (RequestDelegate)(ctx =>
                StreamAsync(ctx, selector))).DisableAntiforgery();

            // The client's frames. One request per interaction, which is the cost of not having a socket.
            endpoints.MapPost(pathBase + SendPath + suffix, (RequestDelegate)SendAsync).DisableAntiforgery();

            // "This tab is gone." Sent by pagehide, so a closed tab frees its session now rather than after the
            // grace period — the socket gets this for free from its own close.
            endpoints.MapPost(pathBase + LeavePath + suffix, (RequestDelegate)LeaveAsync).DisableAntiforgery();
        }
    }

    // The session a fallback request names: its Rask-Session header, or the path of a runtime from before the header.
    private static string? NamedSession(HttpContext ctx) =>
        ctx.Request.Headers[SessionHeader] is { Count: 1 } header && !string.IsNullOrEmpty(header[0])
            ? header[0]
            : (string?)ctx.Request.RouteValues["sessionId"];

    // A browser stamps every request with where it came from, and "cross-site" is a page on another site driving
    // this one. Refused beside the Origin check. A missing header — a non-browser client, an older browser — is
    // allowed, the same posture IsSameOrigin takes toward a missing Origin.
    private static bool IsCrossSiteFetch(HttpRequest request) =>
        string.Equals(request.Headers["Sec-Fetch-Site"].ToString(), "cross-site", StringComparison.OrdinalIgnoreCase);

    // A browser says of the request that fills a tab or a frame that it navigates; it can't be made to say it of another. What doesn't say it, a
    // search engine's reader, curl, a browser of before 2023, one on plain http, is answered with the whole page.
    private static bool IsOpenedInABrowser(HttpRequest request) =>
        string.Equals(request.Headers["Sec-Fetch-Mode"].ToString(), "navigate", StringComparison.OrdinalIgnoreCase);

    private static ClaimsPrincipal UserOf(HttpContext ctx) => ctx.User ?? new ClaimsPrincipal(new ClaimsIdentity());

    private static string? StringProperty(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long NumberProperty(JsonElement root, string name, long missing) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n)
            ? n
            : missing;

    // The newest event the tab sent on the connections before this one (rask.ts, `sentBefore`).
    private static long SentBefore(JsonElement root) => NumberProperty(root, "sent", 0);

    // The same, as an HTTP stream's request says it.
    private static long SentBefore(HttpRequest request) =>
        long.TryParse(request.Headers["Rask-Sent"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var sent)
            ? sent
            : 0;

    /// <summary>Holds the response open and writes the session's frames to it as events.</summary>
    private static Task StreamAsync(HttpContext ctx, RaskRootSelector selector) =>
        DataMode.DataChannel.Asks(ctx.Request) ? StreamDataAsync(ctx) : StreamLiveAsync(ctx, selector);

    // A render session's stream.
    private static async Task StreamLiveAsync(HttpContext ctx, RaskRootSelector selector)
    {
        if (StreamSessionId(ctx) is not { } sessionId)
        {
            return;
        }

        var store = ctx.RequestServices.GetRequiredService<LiveSessionStore>();
        var limits = ctx.RequestServices.GetRequiredService<RaskServerLimits>();
        var registry = ctx.RequestServices.GetRequiredService<StreamRegistry>();
        var drain = ctx.RequestServices.GetRequiredService<RaskDrainCoordinator>();
        var resume = ctx.RequestServices.GetRequiredService<SessionResumeSupport>();

        // Counted in the drain exactly like a socket: a shutdown waits for these to finish too.
        using var scope = drain.TrackSocket();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, drain.HardStopping);
        var ct = linked.Token;
        ServerCultureNegotiation.TryNegotiate(ctx.Request, ctx.RequestServices, out var culture);

        await OpenEventStreamAsync(ctx.Response, ct).ConfigureAwait(false);

        var generation = registry.NextGeneration();
        var transport = new SseTransport(ctx.Response.BodyWriter, generation, store.OpenConnection("HTTP stream"), ct);

        // Handed over as values, never spliced into a JSON document: both come straight from the request, and a
        // session id or a resume token carrying a quote would otherwise have been read as the hello's own
        // structure. The resume record travels in a header rather than the query string, because a token in a URL
        // ends up in proxy logs and browser history — and this one rebuilds a page.
        var resumeToken = ctx.Request.Headers["Rask-Resume"].ToString();
        var attach = await AttachAsync(
            sessionId, string.IsNullOrEmpty(resumeToken) ? null : resumeToken, SentBefore(ctx.Request), transport, store,
            limits, UserOf(ctx), resume, selector, store.Metrics, culture, ct, Http.ReaderSeen.Of(ctx)).ConfigureAwait(false);

        if (attach.Status != AttachStatus.Attached || attach.Session is null)
        {
            await RefuseUnknownSessionAsync(transport, generation, limits, ct).ConfigureAwait(false);
            store.Lifecycle.Unattached(transport.Record);
            return;
        }

        var session = attach.Session;
        registry.Set(session.Id, transport);

        try
        {
            // Named AFTER the attach, and naming the session it attached. A resume record rebuilds a lost session
            // under a new id, and the client addresses every POST by id: told the generation first, it would open
            // and flush its queue to the id no server knows any more. Any frame the attach itself sent — a
            // rebuild's render — is already on the wire, and the client holds those until this one arrives.
            await transport.SendAsync(StreamOpenedFrame(generation, session.Id, limits.MaxInboundFrameBytes), ct).ConfigureAwait(false);
            await KeepAliveAsync(transport, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The client went away, the drain's deadline passed, or a newer stream ended this one. All end the stream.
        }
        finally
        {
            NoteStreamEnd(transport.Record, drain.HardStopping);
            await EndStreamAsync(registry, store, session, transport, limits.SessionGracePeriod).ConfigureAwait(false);
        }
    }

    // A stream nothing of ours closed ended with the browser's request, or with the drain's deadline.
    private static void NoteStreamEnd(ConnectionRecord connection, CancellationToken hardStopping)
    {
        if (hardStopping.IsCancellationRequested)
        {
            connection.Ended(ClosedBy.Shutdown, "the drain's deadline passed");
        }

        connection.Ended(ClosedBy.Client, "the browser closed the stream");
    }

    // The session id the stream names, or null — having answered the request — when it may not open one.
    private static string? StreamSessionId(HttpContext ctx)
    {
        if (!IsSameOrigin(ctx.Request) || IsCrossSiteFetch(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return null;
        }

        var sessionId = NamedSession(ctx);
        if (string.IsNullOrEmpty(sessionId))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return null;
        }

        return sessionId;
    }

    private static async Task EndStreamAsync(
        StreamRegistry registry, LiveSessionStore store, LiveSession session, SseTransport transport, TimeSpan grace)
    {
        registry.Remove(session.Id, transport);
        transport.Abort();
        await transport.WaitForWritesAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);

        // Only the connection that still owns the session may arm its grace period: a tab that reconnected has
        // already attached a newer one (#1076). A tab that said it was leaving is not coming back, so its
        // session goes now.
        if (session.DetachTransport(transport))
        {
            session.LastStreamGeneration = transport.Generation;
            store.Disconnected(session, transport, grace);
        }
        else
        {
            store.Lifecycle.Superseded(transport.Record, session);
        }
    }

    private static async Task OpenEventStreamAsync(HttpResponse response, CancellationToken ct)
    {
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        // no-transform is the load-bearing one: a proxy that compresses or buffers this response would hold frames
        // until it had "enough" of them, which for a live page is for ever.
        response.Headers.CacheControl = "no-cache, no-transform";
        response.Headers["X-Accel-Buffering"] = "no";
        await response.Body.FlushAsync(ct).ConfigureAwait(false);
    }

    // Nothing to attach to, and the same answer whether the id never existed or belongs to someone else
    // (#1075). The client reloads, exactly as it does on the socket — which it can only do from an open
    // connection, so the stream still opens first, naming no session.
    private static async Task RefuseUnknownSessionAsync(
        SseTransport transport, int generation, RaskServerLimits limits, CancellationToken ct)
    {
        await transport.SendAsync(StreamOpenedFrame(generation, sessionId: null, limits.MaxInboundFrameBytes), ct).ConfigureAwait(false);
        await transport.SendAsync(SessionUnknownPayload, ct).ConfigureAwait(false);
        await transport.CloseAsync(LiveTransportClose.Normal, "session-unknown", ct).ConfigureAwait(false);
    }

    // Alive between renders: a quiet page still has to look connected to every proxy in the path.
    private static async Task KeepAliveAsync(SseTransport transport, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && transport.IsOpen)
        {
            var finished = await Task.WhenAny(
                transport.Completed, Task.Delay(TimeSpan.FromSeconds(15), ct)).ConfigureAwait(false);

            if (finished == transport.Completed)
            {
                break;
            }

            await transport.HeartbeatAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     <c>{"type":"stream","session":…,"limit":B,"generation":N}</c> — the frame that opens an HTTP connection.
    ///     <c>limit</c> is <c>MaxInboundFrameBytes</c>: a POST carries a batch, and the client packs each within it so
    ///     the cap stays a per-frame one, as on the socket, rather than refusing a batch of frames that each fit. Written
    ///     through a JSON writer rather than interpolated: the session id comes from the request's route when the
    ///     attach found nothing, and must not be able to add structure of its own.
    /// </summary>
    private static byte[] StreamOpenedFrame(int generation, string? sessionId, int maxFrameBytes)
    {
        var buffer = new ArrayBufferWriter<byte>(96);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "stream"u8);
            if (sessionId is not null)
            {
                writer.WriteString("session"u8, sessionId);
            }

            writer.WriteNumber("limit"u8, maxFrameBytes);
            writer.WriteNumber("generation"u8, generation);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Takes the client's frames for a session whose stream is open.</summary>
    private static async Task SendAsync(HttpContext ctx)
    {
        if (DataMode.DataChannel.Asks(ctx.Request))
        {
            await SendDataAsync(ctx).ConfigureAwait(false);
            return;
        }

        if (!IsSameOrigin(ctx.Request) || IsCrossSiteFetch(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var store = ctx.RequestServices.GetRequiredService<LiveSessionStore>();
        var limits = ctx.RequestServices.GetRequiredService<RaskServerLimits>();
        var registry = ctx.RequestServices.GetRequiredService<StreamRegistry>();
        var metrics = store.Metrics;

        var sessionId = NamedSession(ctx);
        // Peek: a POST must not be what keeps a detached session alive (see LiveSessionStore.Peek).
        var session = sessionId is null ? null : store.Peek(sessionId);
        if (session is null
            || !MayDrive(UserOf(ctx), session))
        {
            // The same answer for "no such session" and "not yours", so neither can be probed for.
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // The stream this POST believes it is talking to. A tab that reconnected has a newer one, and an older tab's
        // frames must not reach the session it no longer drives.
        var stream = registry.Current(session.Id, ctx.Request.Headers["Rask-Stream"].ToString());
        if (stream is null)
        {
            ctx.Response.StatusCode = StatusCodes.Status409Conflict;
            return;
        }

        await stream.Inbound.WaitAsync(ctx.RequestAborted).ConfigureAwait(false);
        try
        {
            // Replaced or ended while this request waited its turn — or the tab has since attached another
            // connection, which is the one that speaks for the session now.
            if (!stream.Transport.IsOpen || !session.IsAttached(stream.Transport))
            {
                ctx.Response.StatusCode = StatusCodes.Status409Conflict;
                return;
            }

            // A post carries the browser's credential as it is now; the stream it answers was opened earlier.
            await AdoptPostedUserAsync(session, UserOf(ctx), ctx.RequestAborted).ConfigureAwait(false);

            await ReceiveFramesAsync(ctx, session, stream.Transport, store, limits, registry, metrics)
                .ConfigureAwait(false);
        }
        finally
        {
            stream.Inbound.Release();
        }
    }

    private static async Task ReceiveFramesAsync(
        HttpContext ctx,
        LiveSession session,
        SseTransport stream,
        LiveSessionStore store,
        RaskServerLimits limits,
        StreamRegistry registry,
        RaskMetrics? metrics)
    {
        using var body = await ReadBodyAsync(ctx, limits, metrics).ConfigureAwait(false);
        if (body is null)
        {
            return;
        }

        using var doc = ParseBatch(ctx, body);
        if (doc is null)
        {
            return;
        }

        if (!AdmitBatch(ctx, doc.RootElement, body.Length, session, limits, registry, metrics, out var perFrame))
        {
            DropFrames(session, doc.RootElement, 0);
            return;
        }

        await DispatchFramesAsync(ctx, session, stream, doc.RootElement, perFrame, store, limits, registry, metrics)
            .ConfigureAwait(false);
    }

    // A POST's body, or null — having answered the request — when it is not JSON or is past the frame cap.
    private static async Task<MemoryStream?> ReadBodyAsync(HttpContext ctx, RaskServerLimits limits, RaskMetrics? metrics)
    {
        if (RefusesBody(ctx, limits, metrics))
        {
            return null;
        }

        // Read through the cap rather than trusting Content-Length alone, which a chunked request does not carry: the
        // same bound the socket enforces while it reassembles a message.
        var body = new MemoryStream();
        var chunk = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            int read;
            while ((read = await ctx.Request.Body.ReadAsync(chunk, ctx.RequestAborted).ConfigureAwait(false)) > 0)
            {
                if (body.Length + read > limits.MaxInboundFrameBytes)
                {
                    RejectTooLarge(ctx, metrics);
                    await body.DisposeAsync().ConfigureAwait(false);
                    return null;
                }

                await body.WriteAsync(chunk.AsMemory(0, read), ctx.RequestAborted).ConfigureAwait(false);
            }
        }
        catch
        {
            await body.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }

        return body;
    }

    // A POST's frames, in the order the tab sent them.
    private static async Task DispatchFramesAsync(
        HttpContext ctx,
        LiveSession session,
        SseTransport stream,
        JsonElement batch,
        int perFrame,
        LiveSessionStore store,
        RaskServerLimits limits,
        StreamRegistry registry,
        RaskMetrics? metrics)
    {
        var index = 0;
        foreach (var frame in batch.EnumerateArray())
        {
            index++;
            if (!IsFrame(frame, out var hasType, out var type))
            {
                continue;
            }

            // The stream's lifetime, not this request's: a handler queued here runs after the 204 has gone.
            var outcome = await ProcessFrameAsync(
                session, frame, hasType, type, perFrame, store, limits, metrics, stream.Lifetime)
                .ConfigureAwait(false);

            if (outcome.Status == FrameStatus.Refused)
            {
                // A breaker tripped. The stream is what ends; this request says so — and the frames behind the
                // refused one are never dispatched.
                DropFrames(session, batch, index);
                EndForPolicy(ctx, registry, session, outcome.Reason!);
                return;
            }
        }

        ctx.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    // A POST's frames from `skip` on that will not be dispatched hand back the files they named.
    private static void DropFrames(LiveSession session, JsonElement batch, int skip)
    {
        if (batch.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var frame in batch.EnumerateArray().Skip(skip))
        {
            DispatchedUploads.Dropped(session, frame);
        }
    }

    private static bool IsFrame(JsonElement frame, out bool hasType, out JsonElement type)
    {
        type = default;
        hasType = frame.ValueKind == JsonValueKind.Object
                  && frame.TryGetProperty("type", out type) && type.ValueKind == JsonValueKind.String;
        return frame.ValueKind == JsonValueKind.Object;
    }

    private static bool RefusesBody(HttpContext ctx, RaskServerLimits limits, RaskMetrics? metrics)
    {
        if (!ctx.Request.HasJsonContentType())
        {
            ctx.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return true;
        }

        if (ctx.Request.ContentLength > limits.MaxInboundFrameBytes)
        {
            RejectTooLarge(ctx, metrics);
            return true;
        }

        return false;
    }

    private static void RejectTooLarge(HttpContext ctx, RaskMetrics? metrics)
    {
        metrics?.FrameRejected("size");
        ctx.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
    }

    private static JsonDocument? ParseBatch(HttpContext ctx, MemoryStream body)
    {
        try
        {
            return JsonDocument.Parse(body.GetBuffer().AsMemory(0, (int)body.Length));
        }
        catch (JsonException)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return null;
        }
    }

    // Whether the batch may be dispatched; when not, the request has been answered.
    private static bool AdmitBatch(
        HttpContext ctx,
        JsonElement batch,
        long bodyLength,
        LiveSession session,
        RaskServerLimits limits,
        StreamRegistry registry,
        RaskMetrics? metrics,
        out int perFrame)
    {
        perFrame = 0;

        // An array, because a client batches whatever piled up while a POST was in flight — which is how
        // arrival order survives a transport that has no ordering of its own.
        if (batch.ValueKind != JsonValueKind.Array)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return false;
        }

        var count = batch.GetArrayLength();
        if (count == 0)
        {
            ctx.Response.StatusCode = StatusCodes.Status204NoContent;
            return false;
        }

        // The socket's frame-rate cap, counted per batch. A flood ends the stream the way it ends a socket, so
        // the client reconnects against the intact session and resumes from current state.
        if (limits.MaxInboundFramesPerSecond > 0
            && !registry.TryAdmit(session.Id, count, limits.MaxInboundFramesPerSecond))
        {
            metrics?.FrameRejected("rate");
            EndForPolicy(ctx, registry, session, "frame rate");
            return false;
        }

        // The backlog cap needs a byte count per frame, not an exact one, and dividing the body keeps this
        // allocation-free — measuring each frame would re-serialise it.
        perFrame = (int)Math.Max(1, bodyLength / count);
        return true;
    }

    private static void EndForPolicy(HttpContext ctx, StreamRegistry registry, LiveSession session, string reason)
    {
        registry.Close(session.Id, LiveTransportClose.PolicyViolation, reason);
        ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
    }

    /// <summary>Frees a session whose tab has gone, without waiting out its grace period.</summary>
    private static Task LeaveAsync(HttpContext ctx)
    {
        if (!IsSameOrigin(ctx.Request) || IsCrossSiteFetch(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        var store = ctx.RequestServices.GetRequiredService<LiveSessionStore>();
        var registry = ctx.RequestServices.GetRequiredService<StreamRegistry>();

        var sessionId = NamedSession(ctx);
        var session = sessionId is null ? null : store.Peek(sessionId);
        if (session is null
            || !MayDrive(UserOf(ctx), session))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        // Only the tab that still owns the stream may end it: a request from a tab that has already been replaced
        // would otherwise close the page its successor is driving. An ordinary ending, not a violation — and the
        // stream's cleanup frees the session at once rather than after the grace period.
        var generation = ctx.Request.Headers["Rask-Stream"].ToString();
        if (registry.Current(session.Id, generation) is { } current)
        {
            session.Leaving = true;
            current.Transport.Record.Ended(ClosedBy.Client, "the tab left");
            registry.Close(session.Id, LiveTransportClose.Normal, "leave");
        }
        else if (!session.HasOpenTransport
                 && int.TryParse(generation, NumberStyles.Integer, CultureInfo.InvariantCulture, out var named)
                 && named == session.LastStreamGeneration)
        {
            // A closing tab tears its stream down while this request is on its way, so the stream's cleanup
            // often runs first and has already armed the grace period. The generation still names the last
            // stream this session had, and nothing has attached since: it is the same tab, and it has gone.
            store.ScheduleRemoval(session.Id, TimeSpan.Zero, SessionRemoval.Left);
        }

        ctx.Response.StatusCode = StatusCodes.Status204NoContent;
        return Task.CompletedTask;
    }

    // A breaker tripped. Close politely: the client reconnects (hello) against the intact session and resumes from
    // current state.
    private static async Task<bool> BreakerTrippedAsync(WebSocket ws, LiveSession? session, WebSocketTransport transport,
        JsonElement root, bool hasType, JsonElement t, int length, LiveSessionStore store, RaskServerLimits limits, CancellationToken ct)
    {
        if (Heard(session, transport, root)
            && await ProcessFrameAsync(session, root, hasType, t, length, store, limits, store.Metrics, ct)
                .ConfigureAwait(false) is { Status: FrameStatus.Refused } refused)
        {
            await ClosePolicyViolationAsync(ws, transport.Record, refused.Reason!).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    private static async Task RunSocketLoop(WebSocket ws, LiveSessionStore store, RaskServerLimits limits,
        ClaimsPrincipal wsUser, SessionResumeSupport resume, RaskRootSelector selector,
        CancellationToken ct, CancellationToken stopping, CultureNegotiation resumeCulture = default, Http.ReaderSeen seen = default,
        HttpRequest? upgrade = null)
    {
        using var abortReg = AbortWhen(ws, stopping);
        var metrics = store.Metrics;

        // One transport for this connection: what the session sends through, and what the detach compares against.
        var transport = new WebSocketTransport(ws, store.OpenConnection("WebSocket"));
        LiveSession? session = null;
        using var reader = new SocketReader(ws, transport.Record, limits, metrics, ct);

        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                if (await reader.ReceiveAsync().ConfigureAwait(false) is not { } payload)
                {
                    break;
                }

                using var doc = OpenFrame(payload, session, out var hasType, out var t);
                if (doc is null)
                {
                    continue;
                }

                var root = doc.RootElement;
                if (session is null && upgrade is not null && hasType && t.ValueEquals("hello"u8) && DataMode.DataHello.Asks(root))
                {
                    await RunDataSocketAsync(ws, reader, root, upgrade, wsUser, transport, limits, ct).ConfigureAwait(false);
                    return;
                }

                if (hasType && t.ValueEquals("hello"u8))
                {
                    (var stop, session) = await HelloAsync(
                        ws, root, session, transport, store, limits, wsUser, resume, selector, resumeCulture, seen, ct)
                        .ConfigureAwait(false);
                    if (stop)
                    {
                        break;
                    }

                    continue;
                }

                if (await BreakerTrippedAsync(ws, session, transport, root, hasType, t, payload.Length, store, limits, ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException)
        {
            // The host is stopping or the idle timeout fired, or the client dropped the connection mid-frame: the
            // loop ends, finally detaches, and the session waits out its grace period.
            NoteSocketFault(transport.Record, ex, stopping);
        }
        finally
        {
            await EndSocketAsync(ws, session, transport, store, limits).ConfigureAwait(false);
        }
    }

    // Why a socket's loop ended in a fault: the host's deadline, the request going, or the connection failing. A
    // close without its handshake is how a browser that was killed or lost its network leaves.
    private static void NoteSocketFault(ConnectionRecord connection, Exception ex, CancellationToken stopping)
    {
        if (stopping.IsCancellationRequested)
        {
            connection.Ended(ClosedBy.Shutdown, "the drain's deadline passed");
        }
        else if (ex is WebSocketException { WebSocketErrorCode: WebSocketError.ConnectionClosedPrematurely })
        {
            connection.Ended(ClosedBy.Client, "closed without the close handshake");
        }
        else if (ex is WebSocketException socket)
        {
            connection.Ended(ClosedBy.Error, socket.WebSocketErrorCode.ToString());
        }
        else
        {
            connection.Ended(ClosedBy.Client, "the request was aborted");
        }
    }

    /// <summary>
    ///     One socket's inbound side: its receive buffers, its idle timer and its frame-rate window, allocated
    ///     once per connection so that reading a message allocates nothing.
    /// </summary>
    private sealed class SocketReader(
        WebSocket ws, ConnectionRecord connection, RaskServerLimits limits, RaskMetrics? metrics, CancellationToken ct)
        : IDisposable
    {
        // Rented, and handed back when the socket closes: a reconnect storm reuses the arrays instead of
        // allocating 16 KB per connection.
        private readonly byte[] _buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);

        // Only a message split over several frames needs this, and a browser sends an event as one frame, so
        // it is made on the first split message rather than paid by every socket. One that grew past
        // KeptMessageBytes is let go after its message instead of pinning up to MaxInboundFrameBytes.
        private const int KeptMessageBytes = 64 * 1024;
        private ArrayBufferWriter<byte>? _message;

        // One connection-scoped CTS for the idle-socket timeout (null when disabled). Armed across the
        // whole inbound message — first frame and every continuation fragment — and disarmed while the
        // message is dispatched, so a mid-fragment stall is reclaimed too and we don't allocate a CTS
        // per message. CancelAfter just reschedules the one internal timer.
        private readonly CancellationTokenSource? _idleCts = limits.IdleSocketTimeout > TimeSpan.Zero
            ? CancellationTokenSource.CreateLinkedTokenSource(ct)
            : null;

        // Sliding one-second window for the inbound frame-rate cap (limits.MaxInboundFramesPerSecond).
        private long _rateWindowStartTick = Environment.TickCount64;
        private int _framesInWindow;

        // Disposed after the receive loop exits. No payload outlives its loop iteration — the JsonDocument over
        // it is disposed there, so anything kept past it was already copied — so the buffer can go back.
        public void Dispose()
        {
            _idleCts?.Dispose();
            ArrayPool<byte>.Shared.Return(_buffer);
        }

        /// <summary>
        ///     Receives one whole message: the payload, or <c>null</c> when the loop should stop — the peer
        ///     closed, went idle, streamed a message past the size cap, or sent too many.
        /// </summary>
        /// <remarks>
        ///     Called once per inbound message, so its state machine comes from a pool rather than the heap:
        ///     the loop stays allocation-free per frame, as it was when this body lived inside it.
        /// </remarks>
        [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
        public async ValueTask<ReadOnlyMemory<byte>?> ReceiveAsync()
        {
            if (await ReceiveMessageAsync().ConfigureAwait(false) is not { } payload)
            {
                return null;
            }

            if (OverFrameRate())
            {
                metrics?.FrameRejected("rate");
                await ClosePolicyViolationAsync(ws, connection, "frame rate").ConfigureAwait(false);
                return null;
            }

            return payload;
        }

        [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
        private async ValueTask<ReadOnlyMemory<byte>?> ReceiveMessageAsync()
        {
            // Arm the idle timer for this whole message-receive cycle; the finally disarms it
            // before dispatch so a slow handler doesn't trip it. A fired timer (not a shutdown)
            // means the client went silent mid-stream — close the socket (the session survives for
            // reconnect under the grace period).
            // The previous message has been dispatched; a split message that grew the accumulator large is let go.
            if (_message is { Capacity: > KeptMessageBytes })
            {
                _message = null;
            }

            _idleCts?.CancelAfter(limits.IdleSocketTimeout);
            var receiveToken = _idleCts?.Token ?? ct;
            try
            {
                var result = await ws.ReceiveAsync(_buffer, receiveToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    NoteClientClose();
                    return null;
                }

                // Hot path: single-fragment message. Parse JSON directly from the
                // receive buffer slice — no UTF-8 string decode, no accumulator copy.
                return result.EndOfMessage
                    ? _buffer.AsMemory(0, result.Count)
                    : await ReceiveFragmentsAsync(result.Count, receiveToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (_idleCts is not null && _idleCts.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                metrics?.FrameRejected("idle");
                connection.Ended(ClosedBy.Timeout, "idle timeout");
                await ClosePolicyViolationAsync(ws, "idle timeout").ConfigureAwait(false);
                return null;
            }
            finally
            {
                _idleCts?.CancelAfter(Timeout.InfiniteTimeSpan);
            }
        }

        [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
        private async ValueTask<ReadOnlyMemory<byte>?> ReceiveFragmentsAsync(int firstCount, CancellationToken receiveToken)
        {
            var message = _message ??= new ArrayBufferWriter<byte>(_buffer.Length);
            message.ResetWrittenCount();
            if (firstCount > 0)
            {
                message.Write(_buffer.AsSpan(0, firstCount));
            }

            WebSocketReceiveResult result;
            do
            {
                // Same idle token covers continuation fragments, so a client that stalls
                // mid-message is reclaimed too.
                result = await ws.ReceiveAsync(_buffer, receiveToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    NoteClientClose();
                    return null;
                }

                if (result.Count > 0)
                {
                    message.Write(_buffer.AsSpan(0, result.Count));
                }

                // Abort a socket that streams a frame past the cap rather than buffering it
                // whole — bounds per-socket memory against a fragmented-frame DoS.
                if (message.WrittenCount > limits.MaxInboundFrameBytes)
                {
                    metrics?.FrameRejected("size");
                    connection.Ended(ClosedBy.Server, "frame size");
                    try { ws.Abort(); }
                    catch { /* already gone: the frame is refused either way */ }

                    return null;
                }
            } while (!result.EndOfMessage);

            return message.WrittenMemory;
        }

        // The browser's close frame: its status says whether the tab went (1001), closed on purpose (1000) or another,
        // and its reason why (auth-changed, session-expired, …).
        private void NoteClientClose() =>
            connection.Ended(ClosedBy.Client, ClientCloseReason.Describe(ws.CloseStatus, ws.CloseStatusDescription));

        // Inbound frame-rate cap: count every completed receive over a sliding one-second
        // window and close the socket on a flood, before the per-frame parse. Bounds
        // a small-frame CPU DoS that the size cap and handler backpressure don't cover. The
        // client reconnects (hello) against the intact session and resumes from current
        // state, same as the handler-backlog breaker.
        private bool OverFrameRate()
        {
            if (limits.MaxInboundFramesPerSecond <= 0)
            {
                return false;
            }

            var nowTick = Environment.TickCount64;
            if (nowTick - _rateWindowStartTick >= 1000)
            {
                _rateWindowStartTick = nowTick;
                _framesInWindow = 0;
            }

            return ++_framesInWindow > limits.MaxInboundFramesPerSecond;
        }
    }

    // A malformed frame must not tear down the session. The receive loop's only
    // catches are OperationCanceledException / WebSocketException, so an unguarded
    // JsonException here would propagate to the finally and detach the socket —
    // letting one bad (buggy or adversarial) frame drop the whole live session.
    // Skip it and keep serving; the size cap above still bounds memory.
    //
    // A valid-JSON but non-object root (a bare array / number / string) would make the
    // TryGetProperty calls below throw InvalidOperationException — another way one bad
    // frame could tear the session down. Skip it like a malformed frame.
    private static JsonDocument? OpenFrame(
        ReadOnlyMemory<byte> payload, LiveSession? session, out bool hasType, out JsonElement type)
    {
        hasType = false;
        type = default;
        if (payload.Length == 0 || SafeParse(payload) is not { } doc)
        {
            return null;
        }

        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            doc.Dispose();
            return null;
        }

        // Only once there is a session to attribute it to: the hello that creates one arrives first.
        if (session is not null && RaskDevToolsHook.Active is { } devTools)
        {
            devTools.FrameReceived(session, payload.Length, root);
        }

        // Match the frame "type" against the UTF-8 literals directly (ValueEquals) instead of
        // materializing a string per frame — this runs on every inbound frame (keystroke,
        // 60 Hz scroll, click), and the string was allocated only to == four constants.
        hasType = root.TryGetProperty("type", out type) && type.ValueKind == JsonValueKind.String;
        return doc;
    }

    private static CancellationTokenRegistration AbortWhen(WebSocket ws, CancellationToken stopping) =>
        stopping.Register(() =>
        {
            try { ws.Abort(); }
            catch { /* the socket is already gone, which is what aborting it was for */ }
        });

    // A socket another hello has replaced speaks for the session no longer. Its loop runs on
    // until the socket itself dies, and a frame from it must not dispatch: that socket was
    // admitted for the principal the session had THEN, which a sign-in on the new socket may
    // have changed since. Dropped rather than closed, so a duplicated tab holding the same id
    // does not fall into a reconnect tug-of-war with the original.
    private static bool Heard([NotNullWhen(true)] LiveSession? session, WebSocketTransport transport, JsonElement frame)
    {
        if (session is not null && session.IsAttached(transport))
        {
            return true;
        }

        // Dropped, and the files it named handed back with it: no handler of this socket's will ever be handed them.
        if (session is not null)
        {
            DispatchedUploads.Dropped(session, frame);
        }

        return false;
    }

    /// <summary>
    ///     The session a <c>hello</c> attaches the socket to, or <c>Stop</c> when the socket must end.
    /// </summary>
    private static async Task<(bool Stop, LiveSession? Session)> HelloAsync(
        WebSocket ws,
        JsonElement root,
        LiveSession? session,
        WebSocketTransport transport,
        LiveSessionStore store,
        RaskServerLimits limits,
        ClaimsPrincipal wsUser,
        SessionResumeSupport resume,
        RaskRootSelector selector,
        CultureNegotiation resumeCulture,
        Http.ReaderSeen seen,
        CancellationToken ct)
    {
        // One session per socket. The client sends exactly one hello per connection, so a
        // second is a protocol violation — and honouring it leaked: it re-pointed this loop
        // at another session without detaching the first, and with a resume token it built
        // one more session per frame (#1059).
        if (session is not null)
        {
            store.Metrics?.FrameRejected("hello");
            await ClosePolicyViolationAsync(ws, transport.Record, "hello").ConfigureAwait(false);
            return (true, session);
        }

        var attach = await AttachAsync(
            StringProperty(root, "session"), StringProperty(root, "resume"), SentBefore(root), transport, store, limits,
            wsUser, resume, selector, store.Metrics, resumeCulture, ct, seen).ConfigureAwait(false);

        if (attach.Status == AttachStatus.Unknown)
        {
            // Nothing to attach to, and nothing that says whether the id ever existed.
            transport.Record.Ended(ClosedBy.Server, "session unknown");
            await SendSessionUnknownAsync(ws, ct).ConfigureAwait(false);
            return (true, null);
        }

        // Ignored leaves the socket waiting for a hello it can attach.
        return (false, attach.Status == AttachStatus.Ignored ? null : attach.Session);
    }

    private static async Task EndSocketAsync(
        WebSocket ws, LiveSession? session, WebSocketTransport transport, LiveSessionStore store, RaskServerLimits limits)
    {
        // A loop that ended with nothing noted: the browser's close the socket's state shows, or the request going.
        transport.Record.Ended(ClosedBy.Client, ws.CloseStatus is { } status
            ? ClientCloseReason.Describe(status, ws.CloseStatusDescription)
            : "the request was aborted");

        // Only when this loop's socket is still the attached one. A tab that reconnected before the
        // server noticed this socket die has attached a new one already: detaching, counting the
        // disconnect or arming removal here would do all three to the live connection (#1076).
        if (session is null)
        {
            store.Lifecycle.Unattached(transport.Record);
        }
        else if (session.DetachTransport(transport))
        {
            store.Disconnected(session, transport, limits.SessionGracePeriod);
        }
        else
        {
            store.Lifecycle.Superseded(transport.Record, session);
        }

        if (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseReceived)
        {
            using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", closeCts.Token).ConfigureAwait(false); }
            catch { /* a courtesy close: a peer that cannot take it is closed regardless */ }
        }
    }

    /// <summary>Whether a frame left the connection usable.</summary>
    internal enum FrameStatus
    {
        /// <summary>Handled (or ignored). Keep reading.</summary>
        Handled,

        /// <summary>A safety cap tripped; this connection has to end, and <c>Reason</c> says which.</summary>
        Refused,
    }

    /// <summary>The outcome of one inbound frame.</summary>
    internal readonly record struct FrameOutcome(FrameStatus Status, string? Reason);

    /// <summary>
    ///     Handles one inbound frame for an attached session: a navigation, a JS round-trip reply, a .NET
    ///     invocation, or an event handler dispatched in arrival order.
    /// </summary>
    /// <remarks>
    ///     Written against the session rather than a socket, so every transport runs the same protocol. The
    ///     backpressure breaker RETURNS rather than closing anything: a WebSocket ends with a close frame, a
    ///     Server-Sent Events stream by completing its response, and a POST by answering — which of those to
    ///     do is the caller's business, not this method's.
    /// </remarks>
    internal static ValueTask<FrameOutcome> ProcessFrameAsync(
        LiveSession session,
        JsonElement root,
        bool hasType,
        JsonElement type,
        int payloadLength,
        LiveSessionStore store,
        RaskServerLimits limits,
        RaskMetrics? metrics,
        CancellationToken ct)
    {
        if (session.SuppressEventsUntilReconnect)
        {
            // Auth handoff in flight: a redeem fetch + reconnect are happening on the client. Drop
            // everything except a future hello (handled before this) — and the files it named with it.
            return new(Dropped(session, root, new FrameOutcome(FrameStatus.Handled, null)));
        }

        if (hasType && QueuedBehindEvents(session, root, type, payloadLength, store, limits, metrics, ct) is { } queued)
        {
            return new(queued);
        }

        if (hasType && HandledInline(session, root, type, store))
        {
            return new(new FrameOutcome(FrameStatus.Handled, null));
        }

        if (hasType && type.ValueEquals("batch"u8))
        {
            return new(ProcessBatch(session, root, payloadLength, store, limits, metrics, ct));
        }

        if (EventBatch.HandlerIdOf(root) is not { } handlerId)
        {
            return new(Dropped(session, root, new FrameOutcome(FrameStatus.Handled, null)));
        }

        // Dispatch the handler in ARRIVAL order while keeping the caller's reader alive, so async handlers can
        // interleave with the jsResult / dotNetInvoke frames they are awaiting (those paths run inline above —
        // never through DispatchHandlerAsync). The chain is rebuilt per message: capture the prior tail, assign
        // a new continuation that awaits it before dispatching, and store that as the next tail.
        //
        // Why not Task.Run + session.Lock.WaitAsync (the prior shape): SemaphoreSlim is FIFO based on the order
        // callers invoke WaitAsync, not the order Task.Run was invoked. Under ThreadPool contention, two
        // messages spawned input→submit can race and acquire the lock submit→input — letting submit handlers
        // read a stale EditContext that the preceding input handler had not applied yet. The async chaining
        // below pins start-of-dispatch order to arrival order without blocking the reader.
        var payloadBytes = (long)payloadLength;
        if (!AdmitHandler(session, store, limits, metrics, payloadBytes))
        {
            return new(Dropped(session, root, new FrameOutcome(FrameStatus.Refused, "handler backlog")));
        }

        // We clone the JSON element because the JsonDocument's backing buffer is disposed by the caller once
        // this frame is handled.
        var capturedRoot = root.Clone();
        session.SubmitsArrived(capturedRoot);
        session.EnqueueOnHandlerChain(previous => ChainHandlerDispatchAsync(
            previous,
            store,
            session,
            handlerId,
            capturedRoot,
            payloadBytes,
            metrics,
            limits.HandlerTimeout,
            ct));

        return new(new FrameOutcome(FrameStatus.Handled, null));
    }

    // A frame that is not dispatched hands back the uploads it named on the way out: no handler will be handed
    // them, so the chain link that releases a dispatched frame's files never sees these (DispatchedUploads).
    private static FrameOutcome Dropped(LiveSession session, JsonElement frame, FrameOutcome outcome)
    {
        DispatchedUploads.Dropped(session, frame);
        return outcome;
    }

    // The frames that are not events and still wait for the events read before them: a navigation, and the
    // browser asking whether it holds every page sent to it. Null for any other frame.
    private static FrameOutcome? QueuedBehindEvents(
        LiveSession session,
        JsonElement root,
        JsonElement type,
        int payloadLength,
        LiveSessionStore store,
        RaskServerLimits limits,
        RaskMetrics? metrics,
        CancellationToken ct)
    {
        if (type.ValueEquals("navigate"u8))
        {
            return QueueNavigation(session, root, payloadLength, store, limits, metrics, ct);
        }

        return type.ValueEquals("caughtUp"u8)
            ? QueueCaughtUp(session, root, payloadLength, store, limits, metrics)
            : null;
    }

    // A link the reader pressed, or Back: queued behind the handlers read before it, so the reader goes on
    // reading while its page loads — and the next link pressed ends that wait instead of sitting it out.
    private static FrameOutcome QueueNavigation(
        LiveSession session,
        JsonElement root,
        int payloadLength,
        LiveSessionStore store,
        RaskServerLimits limits,
        RaskMetrics? metrics,
        CancellationToken ct)
    {
        var path = root.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;
        if (string.IsNullOrEmpty(path))
        {
            return new FrameOutcome(FrameStatus.Handled, null);
        }

        var payloadBytes = (long)payloadLength;
        if (!AdmitHandler(session, store, limits, metrics, payloadBytes))
        {
            return new FrameOutcome(FrameStatus.Refused, "handler backlog");
        }

        var query = root.TryGetProperty("query", out var q) && q.ValueKind == JsonValueKind.String
            ? q.GetString() ?? string.Empty
            : string.Empty;
        var replace = root.TryGetProperty("replace", out var rEl) && rEl.ValueKind == JsonValueKind.True;

        session.NavigationRead();
        session.EnqueueOnHandlerChain(previous => ChainNavigationAsync(
            previous, store, session, path, query, replace, payloadBytes, ct));

        return new FrameOutcome(FrameStatus.Handled, null);
    }

    // One navigation's link on the handler chain. Skipped when a newer one is already queued behind it: the
    // reader asked for that page since, and this one would be rendered only to be replaced.
    private static async Task ChainNavigationAsync(
        Task previous,
        LiveSessionStore store,
        LiveSession session,
        string path,
        string query,
        bool replace,
        long payloadBytes,
        CancellationToken ct)
    {
        try
        {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            if (session.NavigationStarts())
            {
                await HandleNavigateAsync(session, path, query, replace, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // The connection closed, or the session went, while this waited its turn.
        }
        finally
        {
            session.DecrementPendingHandlers();
            store.HandlerDequeued();
            session.SubtractPendingHandlerBytes(payloadBytes);
        }
    }

    // The events one browser task produced, in one frame: every handler runs in the order its event happened,
    // each seeing what the one before left, and the page is rendered ONCE after the last. A link of its own on
    // the handler chain, so it keeps arrival order with the frames around it exactly as a single event does.
    private static FrameOutcome ProcessBatch(
        LiveSession session,
        JsonElement root,
        int payloadLength,
        LiveSessionStore store,
        RaskServerLimits limits,
        RaskMetrics? metrics,
        CancellationToken ct)
    {
        if (!root.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
        {
            return Dropped(session, root, new FrameOutcome(FrameStatus.Handled, null));
        }

        var count = EventBatch.CountEvents(events);
        if (count == 0)
        {
            return Dropped(session, root, new FrameOutcome(FrameStatus.Handled, null));
        }

        // A batch is one frame to the transport's rate cap, so what it carries is counted here: framing a flood
        // as batches must not multiply how many handlers a client may run in a second.
        if (count > EventBatch.MaxEvents
            || (limits.MaxInboundFramesPerSecond > 0
                && !session.AdmitBatchedEvents(count, limits.MaxInboundFramesPerSecond)))
        {
            metrics?.FrameRejected("rate");
            return Dropped(session, root, new FrameOutcome(FrameStatus.Refused, "event batch"));
        }

        // ONE dispatch to the backlog caps, which bound what is queued: a batch is one link on the chain and one
        // cloned payload, however many events it carries. Counted per event, a page of sixty charts would trip a
        // host whose cap is lower than sixty, where sixty frames run one after another never did.
        var payloadBytes = (long)payloadLength;
        if (!AdmitHandler(session, store, limits, metrics, payloadBytes))
        {
            return Dropped(session, root, new FrameOutcome(FrameStatus.Refused, "handler backlog"));
        }

        var capturedEvents = events.Clone();
        session.SubmitsArrived(capturedEvents);
        session.EnqueueOnHandlerChain(previous => ChainBatchDispatchAsync(
            previous,
            store,
            session,
            capturedEvents,
            count,
            payloadBytes,
            metrics,
            limits.HandlerTimeout,
            ct));

        return new FrameOutcome(FrameStatus.Handled, null);
    }

    // A batch's events are numbered in the order they happened, and it is sent again whole or not at all.
    private static long NewestSeq(JsonElement events)
    {
        long newest = -1;
        foreach (var e in events.EnumerateArray())
        {
            newest = Math.Max(newest, SeqOf(e));
        }

        return newest;
    }

    // The frames answered on the reader itself, without a render.
    private static bool HandledInline(LiveSession session, JsonElement root, JsonElement type, LiveSessionStore store)
    {
        if (type.ValueEquals("jsResult"u8))
        {
            // Round-trip reply for an IJSRuntime.InvokeAsync<T> call. The base JSRuntime class manages its
            // own pending-task dictionary keyed by the taskId we passed out in jsInvokes; calling EndInvokeJS
            // with the serialised [taskId, success, result|error] triple completes the awaiting ValueTask. No
            // render needed.
            HandleJsResult(session, root);
            return true;
        }

        if (type.ValueEquals("dotNetInvoke"u8))
        {
            // JS-side DotNet.invokeMethodAsync calling into a [JSInvokable] method. Hand off to the public
            // DotNetDispatcher; the runtime completes the call asynchronously and EndInvokeDotNet fires our
            // SendOutOfBandAsync to deliver the result back to the client. No render needed.
            HandleDotNetInvoke(session, root);
            return true;
        }

        if (type.ValueEquals("hibernate"u8))
        {
            // The tab's answer to an offer to hibernate (SessionHibernation). No render needed.
            SessionHibernation.Answered(session, root, store);
            return true;
        }

        // The tab went out of sight or came back: what polls waits for it (PageVisibility), and a tab out of sight long
        // enough is asked to hibernate (SessionHibernation). No render needed.
        if (!PageVisibility.Heard(root, session.Services))
        {
            return false;
        }

        session.Hibernation.Seen(
            session.Services.GetRequiredService<PageVisibility>().Hidden, store.Clock.GetTimestamp());
        return true;
    }

    // Backpressure circuit-breaker: bound both the number of dispatches queued on the chain
    // (MaxPendingHandlers) and their aggregate cloned-payload bytes (MaxPendingHandlerBytes). When handlers
    // drain slower than the client sends (a flood) or the chain head is stuck (a hung handler), the queue —
    // each entry holding a cloned JsonElement — would grow without limit. Trip BEFORE cloning, so the
    // payload that would be dropped is never allocated.
    private static bool AdmitHandler(
        LiveSession session, LiveSessionStore store, RaskServerLimits limits, RaskMetrics? metrics, long payloadBytes)
    {
        var pending = session.IncrementPendingHandlers();
        store.HandlerQueued();
        var pendingBytes = session.AddPendingHandlerBytes(payloadBytes);
        if ((limits.MaxPendingHandlers > 0 && pending > limits.MaxPendingHandlers)
            || (limits.MaxPendingHandlerBytes > 0 && pendingBytes > limits.MaxPendingHandlerBytes))
        {
            session.DecrementPendingHandlers();
            store.HandlerDequeued();
            session.SubtractPendingHandlerBytes(payloadBytes);
            metrics?.FrameRejected("backlog");
            return false;
        }

        return true;
    }

    /// <summary>What a <c>hello</c> did.</summary>
    internal enum AttachStatus
    {
        /// <summary>The frame named no session. Keep reading: nothing was asked for, so nothing is refused.</summary>
        Ignored,

        /// <summary>The connection is attached to a session and has been counted.</summary>
        Attached,

        /// <summary>
        ///     No session to attach to: this host never had that id, or the sender does not own it. The
        ///     caller answers the unknown-session frame and ends the connection — the same answer either
        ///     way, so a prober cannot tell the two apart (#1075).
        /// </summary>
        Unknown,
    }

    /// <summary>The session this connection is now driving.</summary>
    internal readonly record struct AttachOutcome(AttachStatus Status, LiveSession? Session);

    /// <summary>
    ///     Attaches a connection to the session its <c>hello</c> names, resuming one this host never had
    ///     when the client carries a record for it.
    /// </summary>
    /// <remarks>
    ///     Written against <see cref="ILiveTransport" /> rather than a WebSocket, because every transport
    ///     opens the same way: a client names a session, proves it may drive it, and gets a catch-up render
    ///     for whatever it missed. The caller keeps the answer to a refusal, since how "the connection ends"
    ///     is the transport's business.
    /// </remarks>
    internal static async Task<AttachOutcome> AttachAsync(
        string? sessionId,
        string? resumeToken,
        long sentBefore,
        ILiveTransport transport,
        LiveSessionStore store,
        RaskServerLimits limits,
        ClaimsPrincipal user,
        SessionResumeSupport resume,
        RaskRootSelector selector,
        RaskMetrics? metrics,
        CultureNegotiation resumeCulture,
        CancellationToken ct,
        Http.ReaderSeen seen = default)
    {
        if (string.IsNullOrEmpty(sessionId))
        {
            return new AttachOutcome(AttachStatus.Ignored, null);
        }

        // A session that is not this principal's is treated exactly as one that does not exist — resume record
        // and all — so a leaked id tells a stranger nothing, not even that it is live (#1075). Peek, not Get:
        // Get cancels the session's pending removal, which a refused hello must not be able to do. It is
        // cancelled below, once this connection has actually attached.
        var existing = store.Peek(sessionId);
        var session = existing is not null && MayAttach(user, existing) ? existing : null;
        if (session is null)
        {
            var rebuilt = await ResumeAttachAsync(
                sessionId, resumeToken, transport, store, limits, user, resume, selector, metrics, resumeCulture, ct)
                .ConfigureAwait(false);
            ReportRefusedAttach(store, sessionId, existing, user, rebuilt.Status == AttachStatus.Attached);

            // The events the tab sends again may have run on the host that lost it: none of them runs here.
            rebuilt.Session?.SeenUpTo(sentBefore);
            return seen.Told(rebuilt);
        }

        var (kind, waitedSince) = HowItAttaches(session, transport);
        var bytesBefore = session.BytesSent;

        // Counted here rather than inside AttachTransport: the store owns the number, and the session has no
        // reason to know a store exists. A connection that replaces one still attached is not counted again —
        // that one's cleanup will not count its detach.
        if (session.AttachTransport(transport, ct))
        {
            store.SocketAttached();
        }

        // After publishing, not before: a stale connection's cleanup that ran in between could otherwise arm a
        // removal nothing cancels. (The removal also skips a session with an open connection when it fires.)
        store.CancelPendingRemoval(session.Id);
        session.Reattached();

        try
        {
            // Held for later when a handler runs: its link on the chain renders for the new principal instead.
            if (await AdoptUserAsync(session, user, attached: true, ct).ConfigureAwait(false))
            {
                await RenderAttachedAsync(session, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            AbandonAttach(session, transport, store, limits, ex);
            throw;
        }
        finally
        {
            session.AttachSettled();
        }

        store.Lifecycle.Attached(transport.Record, session, kind, waitedSince, bytesBefore);
        return seen.Told(new AttachOutcome(AttachStatus.Attached, session));
    }

    // What the attach line says of a connection about to attach, and the moment it counts the wait from: the page being
    // served for a first connection, the last one going for a reconnect.
    private static (AttachKind Kind, long Since) HowItAttaches(LiveSession session, ILiveTransport transport)
    {
        if (session.Connections == 0)
        {
            return (AttachKind.New, session.CreatedAt);
        }

        return session.HasOpenTransport
            ? (AttachKind.Replace, transport.Record.OpenedAt)
            : (AttachKind.Resume, session.DetachedAt);
    }

    // The wire gives every refusal the same answer, so this line is where an operator learns which it was. It names
    // a fingerprint of the id, never the id — that is the secret a holder drives a session with — and nobody: no
    // claim and no token. An id this host never had whose page was rebuilt from a resume record is every tab after
    // a deploy, and is not reported.
    private static void ReportRefusedAttach(
        LiveSessionStore store, string sessionId, LiveSession? existing, ClaimsPrincipal user, bool rebuilt)
    {
        if (existing is null && rebuilt)
        {
            return;
        }

        var reason = (existing, user.Identity?.IsAuthenticated) switch
        {
            (null, _) when store.RecentRemovals.Find(sessionId) is { } removed => RemovedLately(store, removed),
            (null, _) => "no session has that id",
            (_, true) => "it belongs to another user",
            _ => "it has a user and the connection is anonymous",
        };
        // Anybody can ask for a session that is not theirs, as often as they like. The refusal is theirs every time —
        // the line in the log is not.
        if (!store.RefusedAttachLines.Admit())
        {
            return;
        }

        var fingerprint = SessionFingerprint.Of(sessionId);

        RaskDiagnostics.Report(
            RaskLogLevel.Information, "Rask.Live",
            $"Rask Live: refused to attach a connection to session #{fingerprint}: {reason}."
            + (rebuilt ? " The connection's own page was rebuilt from its resume record." : " The tab reloads."));
    }

    // A session this host had and removed: how long ago, and why — a tab that comes back to one has usually been away,
    // or slow, for longer than the limit that removed it.
    private static string RemovedLately(LiveSessionStore store, RecentRemovals.Entry removed) =>
        string.Create(CultureInfo.InvariantCulture,
            $"no session has that id: it was removed {store.Clock.GetElapsedTime(removed.At).TotalSeconds:0.0} s ago, after {removed.Limit.TotalSeconds:0.#} s — {SessionLifecycleLog.Describe(removed.Why)}");

    // What a re-attached session owes its new connection: the deferred sign-in navigation, then a render.
    private static async Task RenderAttachedAsync(LiveSession session, CancellationToken ct)
    {
        // A page outside the app a hook sent the reader to before this connection opened: nothing else is shown.
        if (await LeaveIfOwedAsync(session).ConfigureAwait(false))
        {
            return;
        }

        var routeState = session.Services.GetRequiredService<RouteState>();
        var destination = session.PendingAuthNavigation is { } url
            ? SplitUrl(url)
            : (routeState.Path, routeState.Query);

        // Before the route moves: this is the render the sign-in handoff deferred its route check to, and a
        // returnUrl is only known to be local, not to be a page this principal may see.
        var guard = await GuardRouteAsync(session, destination.Path, destination.Query).ConfigureAwait(false);
        if (guard.Redirect is { } redirect)
        {
            session.PendingAuthNavigation = null;
            await RenderGuardRedirectAsync(session, redirect, ct).ConfigureAwait(false);
            return;
        }

        // Apply a deferred sign-in/out navigation now that the principal is re-seeded, so the destination
        // page mounts fresh under the new identity (its Mount runs against the redeemed principal). It is
        // rendered as a page reached in place: sent at once, its loads following, and a destination another
        // application owns loads as a page instead (#1094). See LiveSession.PendingAuthNavigation.
        if (session.PendingAuthNavigation is not null)
        {
            session.PendingAuthNavigation = null;
            session.DetachedRenderAnswered();
            await RenderArrivedAsync(session, destination, ct).ConfigureAwait(false);
            return;
        }

        // Only emit a catch-up render when something asked to render during the GET-to-hello handoff window
        // (or while detached across a reconnect). When no drop happened, the browser's HTML still reflects
        // the session state and re-rendering would just re-fire OnRendered on every alive component for no
        // visible change — that's what made Server's initial-mount hook count diverge from WASM's.
        // FlushPendingRenderAsync is a no-op when nothing's pending.
        await session.FlushPendingRenderAsync().ConfigureAwait(false);
    }

    // Moves the session to the guard's redirect and sends it as ONE frame carrying the new address. Inside a
    // handler scope, because moving the route asks for a render of its own: outside one that render goes out
    // first, and the frame with the address is then dropped as a duplicate of it.
    private static async Task RenderGuardRedirectAsync(LiveSession session, GuardRedirect redirect, CancellationToken ct)
    {
        await session.Lock.WaitAsync(ct).ConfigureAwait(false);
        session.InHandlerScope = true;
        try
        {
            if (redirect.AsPage)
            {
                await LeaveForAsync(session, redirect).ConfigureAwait(false);
                return;
            }

            // The page the guard sends to may send the reader on in turn, as any page reached in place may.
            var navigator = session.Services.GetRequiredService<Navigator>();
            using var navigating = navigator.EnterHandler(goesOn: true);
            redirect.ApplyTo(session.Services.GetRequiredService<RouteState>());
            await session.RenderAndSendCoalescingAsync(redirect.Url, true, arriving: true).ConfigureAwait(false);
            await FollowThePageAsync(session, navigator, redirect.Url, replace: true, arriving: true).ConfigureAwait(false);
        }
        finally
        {
            session.InHandlerScope = false;
            session.Lock.Release();
            _ = session.DrainRenderRequestedAfterScope();
        }
    }

    // Renders the page a connection attached to — a sign-in's return page, or one rebuilt from a resume
    // record — as a page reached in place: it is sent at once, and its loads follow.
    //
    // The route moves inside the handler scope, because moving it asks for a render of its own: outside one,
    // that render mounts the page first, with no dispatch to take a navigation its mount makes.
    private static async Task RenderArrivedAsync(
        LiveSession session, (string Path, Rask.Core.Routing.IQueryCollection Query)? moveTo, CancellationToken ct)
    {
        await session.Lock.WaitAsync(ct).ConfigureAwait(false);
        session.InHandlerScope = true;
        try
        {
            using var work = session.EnterWorkScope();
            using var navigating = session.Services.GetRequiredService<Navigator>().EnterHandler(goesOn: true);
            if (moveTo is var (path, query))
            {
                var routeState = session.Services.GetRequiredService<RouteState>();
                routeState.Path = path;
                routeState.Query = query;
            }

            // The browser already names this page, so wherever it sends the reader on replaces that address.
            await EnforceAuthAndRenderAsync(session, null, replace: true, arriving: true).ConfigureAwait(false);
        }
        finally
        {
            session.InHandlerScope = false;
            session.Lock.Release();
            _ = session.DrainRenderRequestedAfterScope();
        }
    }

    private static async Task<AttachOutcome> ResumeAttachAsync(
        string sessionId,
        string? resumeToken,
        ILiveTransport transport,
        LiveSessionStore store,
        RaskServerLimits limits,
        ClaimsPrincipal user,
        SessionResumeSupport resume,
        RaskRootSelector selector,
        RaskMetrics? metrics,
        CultureNegotiation resumeCulture,
        CancellationToken ct)
    {
        // This host has never heard of the session. Before the resume protocol that was the end of it —
        // the client reloaded and the user lost their page. If the client carries a record we can open,
        // rebuild the page around it instead.
        var session = string.IsNullOrEmpty(resumeToken)
            ? null
            : TryResumeSession(sessionId, resumeToken, user, resume, store, metrics, selector);

        if (session is null)
        {
            return new AttachOutcome(AttachStatus.Unknown, null);
        }

        // The rebuilt session has a NEW id. The client learns it from the full frame below, which re-stamps
        // data-rask-root — see LiveSessionBase's full-payload path. Counted like any other attach: the
        // cleanup counts the detach, so an uncounted attach here drove ConnectedCount negative after every
        // deploy (#1059).
        var bytesBefore = session.BytesSent;
        if (session.AttachTransport(transport, ct))
        {
            store.SocketAttached();
        }

        // A resumed session is a NEW DI scope, so its culture starts at the app default. Without this the
        // visitor's language would silently reset the first time the host restarted under them — the one
        // moment resume exists to hide. Under URL languages the record's address names it instead.
        ServerCultureNegotiation.Apply(session.Services, resumeCulture.Culture is null ? null : resumeCulture);

        try
        {
            // The record names a URL and a user, not what that user may see today: a role removed since the
            // record was sealed must not get the page back by resuming it. Nothing is mounted yet, so moving
            // the route here asks nobody for a render.
            // The page is then rendered as one reached in place, behind that same guard: sent at once, its
            // loads following as frames of their own.
            // Nothing of a session built a moment ago runs, so there is nothing to wait behind.
            Adopt(session, user, await AnswerForAsync(session, user, ct).ConfigureAwait(false));
            await RenderArrivedAsync(session, moveTo: null, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AbandonAttach(session, transport, store, limits, ex);
            throw;
        }
        finally
        {
            session.AttachSettled();
        }

        store.Lifecycle.Attached(transport.Record, session, AttachKind.Rebuilt, transport.Record.OpenedAt, bytesBefore);
        return new AttachOutcome(AttachStatus.Attached, session);
    }

    // The attach's render threw — most often the client dropping mid-attach. The caller never learns this
    // connection attached (no outcome is returned), so its cleanup cannot undo it: this does, or the session keeps
    // a dead transport with no removal armed and the connected count never comes back down.
    private static void AbandonAttach(
        LiveSession session, ILiveTransport transport, LiveSessionStore store, RaskServerLimits limits, Exception failure)
    {
        transport.Record.Ended(ClosedBy.Error, "the attach's render failed: " + failure.GetType().Name);
        if (session.DetachTransport(transport))
        {
            store.Disconnected(session, transport, limits.SessionGracePeriod);
        }
    }

    private static Task ClosePolicyViolationAsync(WebSocket ws, ConnectionRecord connection, string reason)
    {
        connection.Ended(ClosedBy.Server, reason);
        return ClosePolicyViolationAsync(ws, reason);
    }

    // Best-effort PolicyViolation close shared by the rate / backlog / idle breakers: the client
    // reconnects (hello) against the intact session. A 2 s deadline bounds a wedged close handshake.
    private static async Task ClosePolicyViolationAsync(WebSocket ws, string reason)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, reason, cts.Token).ConfigureAwait(false);
        }
        catch
        {
            // Socket already faulted / closing — nothing to do.
        }
    }

    private static async Task ChainHandlerDispatchAsync(
        Task previous,
        LiveSessionStore store,
        LiveSession session,
        string handlerId,
        JsonElement root,
        long payloadBytes,
        RaskMetrics? metrics,
        TimeSpan handlerTimeout,
        CancellationToken ct)
    {
        // Taken now, while the session is certainly alive: this much runs as the frame is queued.
        var uploads = DispatchedUploads.StoreFor(session, root);
        try
        {
            try
            {
                await previous.ConfigureAwait(false);
            }
            catch
            {
                // Previous handler's exceptions are already observed and logged inside
                // DispatchHandlerAsync — swallow here so a faulted predecessor doesn't
                // prevent this dispatch from running. The chain is for ordering only.
            }

            session.ForgetUnsettledReads();
            if (session.IsLateSubmit(root))
            {
                // Its form was still submitting as it came: answered, and nothing runs (SubmitsInFlight).
                session.SeenUpTo(SeqOf(root));
            }
            else
            {
                await DispatchHandlerAsync(session, handlerId, root, metrics, handlerTimeout, ct).ConfigureAwait(false);
            }

            // Before the answer goes: the browser lets the form go as it hears it.
            session.SubmitsDone(root);

            // Acknowledge the handler so the client's slow-link pending indicator can
            // resolve — crucially even when the render deduped and no frame was sent
            // (RenderAndSendAsync's HTML/byte dedup returns silently). Opt-in: only a
            // client that stamped a `seq` gets an ack, so seq-less clients keep the exact
            // prior frame contract. The ack rides SendOutOfBandAsync, which serialises on
            // the render lock, so it always lands after this handler's render frame and
            // before the next handler's (the chain awaits this whole task in order).
            if (root.TryGetProperty("seq", out var seqEl)
                && seqEl.ValueKind == JsonValueKind.Number
                && seqEl.TryGetInt64(out var seq))
            {
                await AckAsync(session, seq).ConfigureAwait(false);
            }
        }
        finally
        {
            // Pairs with the Increment/AddPendingHandlerBytes in the receive loop when this dispatch
            // was queued, so the backpressure count and byte total track the live chain depth.
            session.DecrementPendingHandlers();
            store.HandlerDequeued();
            session.SubtractPendingHandlerBytes(payloadBytes);
            session.SubmitsDone(root);
            ReleaseUploads(uploads, session, root);
        }
    }

    // One batch's link on the handler chain. The session's lock is held from the first event to the render after
    // the last: nothing else of this session — a navigation, a timer's render — runs between two of its events,
    // which is also what leaves the handler ids the browser sent meaning what they meant when it sent them.
    private static async Task ChainBatchDispatchAsync(
        Task previous,
        LiveSessionStore store,
        LiveSession session,
        JsonElement events,
        int count,
        long payloadBytes,
        RaskMetrics? metrics,
        TimeSpan handlerTimeout,
        CancellationToken ct)
    {
        var uploads = DispatchedUploads.StoreFor(session, events);
        try
        {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            session.ForgetUnsettledReads();
            var acked = await DispatchBatchAsync(session, events, count, metrics, handlerTimeout, ct)
                .ConfigureAwait(false);
            session.SubmitsDone(events);

            // One ack, for the newest event: the client reads an ack for seq N as every seq up to N being done,
            // and it is sent after the render that answers them all.
            if (acked >= 0)
            {
                await AckAsync(session, acked).ConfigureAwait(false);
            }
        }
        finally
        {
            session.DecrementPendingHandlers();
            store.HandlerDequeued();
            session.SubtractPendingHandlerBytes(payloadBytes);
            session.SubmitsDone(events);
            ReleaseUploads(uploads, session, events);
        }
    }

    // The one release point for staged uploads, which both chain links pass on the way out: after the handler the
    // files were handed to returned, threw or timed out — or when it was never reached (a stale id, a revoked
    // route, a lock wait the closing socket cancelled, an event a sign-in dropped). Readable only inside that
    // handler, a file kept past it would hold the session's upload budget until the tab closed.
    private static void ReleaseUploads(SessionUploadStore? uploads, LiveSession session, JsonElement frame)
    {
        if (uploads is not null)
        {
            DispatchedUploads.Release(uploads, session.Id, frame);
        }
    }

    // Runs a batch's handlers in order under one hold of the session's lock, and answers the newest seq it saw.
    private static async Task<long> DispatchBatchAsync(
        LiveSession session,
        JsonElement events,
        int count,
        RaskMetrics? metrics,
        TimeSpan handlerTimeout,
        CancellationToken ct)
    {
        long acked = -1;
        switch (await EnterSessionAsync(session, NewestSeq(events), ct).ConfigureAwait(false))
        {
            case Entry.Gone:
                return acked;
            case Entry.Resent:
                return NewestSeq(events);
        }

        var submits = EventBatch.AnnounceSubmits(session.View, events);
        session.WhoAnswered = WhoAnswer.OwedToBatch;
        try
        {
            var remaining = count;
            foreach (var e in events.EnumerateArray())
            {
                if (EventBatch.HandlerIdOf(e) is not { } handlerId)
                {
                    continue;
                }

                var last = --remaining == 0;
                acked = Math.Max(acked, SeqOf(e));

                // A sign-in one of them started has handed the browser to a reconnect: what follows is dropped,
                // as the frames after a sign-in's are.
                if (!session.SuppressEventsUntilReconnect)
                {
                    await DispatchBatchedAsync(session, handlerId, e, last, metrics, handlerTimeout, ct)
                        .ConfigureAwait(false);
                }
            }
        }
        finally
        {
            EventBatch.Withdraw(submits);
            session.WhoAnswered = WhoAnswer.PerEvent;
            session.EndBatch();
            session.InHandlerScope = false;
            ReleaseDispatchLock(session);
            _ = session.DrainRenderRequestedAfterScope();
        }

        return acked;
    }

    // One event of a batch, under the lock the batch holds.
    private static async Task DispatchBatchedAsync(
        LiveSession session,
        string handlerId,
        JsonElement root,
        bool last,
        RaskMetrics? metrics,
        TimeSpan handlerTimeout,
        CancellationToken ct)
    {
        // A render made now would rebuild this handler — an earlier event of the batch dirtied its component or
        // one above it — so the page is rendered first and the handler that runs is the one that render
        // registers, exactly as when each event was a frame of its own.
        if (session.RenderOwed && !session.HandlerOutlivesRender(handlerId, root))
        {
            await RenderOwedAsync(session, metrics, settle: false).ConfigureAwait(false);
        }

        if (!session.IsLateSubmit(root))
        {
            await RunBatchedAsync(session, handlerId, root, last, metrics, handlerTimeout, ct).ConfigureAwait(false);
        }

        // The last handler ran nothing, or threw: what the ones before it changed is still to be shown.
        if (last && session.RenderOwed)
        {
            await RenderOwedAsync(session, metrics, settle: true).ConfigureAwait(false);
        }
    }

    private static Task RunBatchedAsync(
        LiveSession session, string handlerId, JsonElement root, bool last, RaskMetrics? metrics, TimeSpan handlerTimeout,
        CancellationToken ct) =>
        RunInSessionAsync(
            session,
            "rask.handler.dispatch",
            handlerId,
            token => session.View.TryInvokeHandlerAsync(handlerId, root, session.EventServices, token),
            metrics,
            handlerTimeout,
            lockHeld: true,
            deferRender: !last,
            seq: -1,
            ct);

    private static long SeqOf(JsonElement e) => NumberProperty(e, "seq", -1);

    // The render a batch owes, made on its own: between two of its events, or after a last one that rendered
    // nothing. A fault in it is reported like a handler's, and the batch goes on.
    // settle: whether it waits for the reads it starts. Not between two events — the handler after it is what
    // the reader is waiting for, and the batch's last render waits for them all.
    private static async Task RenderOwedAsync(LiveSession session, RaskMetrics? metrics, bool settle)
    {
        try
        {
            await EnforceAuthAndRenderAsync(session, null, false, settle: settle).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ReportHandlerFaulted(session, metrics, null, "batch render", ex);
        }
    }

    // Tells the browser a dispatch is done — which is what ends the pressed control's busy mark and the bar.
    // A page that went out with reads still in flight (its budget ran out) is not done: its ack follows them,
    // or the two seconds they are given (LiveSessionBase.DefaultReadsCap), from a continuation, and the chain
    // moves on to the next event meanwhile.
    private static Task AckAsync(LiveSession session, long seq)
    {
        if (session.TakeUnsettledReads() is not { } reads)
        {
            return SendHandlerAckAsync(session, seq);
        }

        // Discarded on purpose: nothing waits for it, and it faults on nothing (RASK093).
        _ = AckAfterAsync(session, seq, reads);
        return Task.CompletedTask;
    }

    private static async Task AckAfterAsync(LiveSession session, long seq, Task reads)
    {
        await reads.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            // What the reads brought is on the wire before the ack.
            await session.RenderAfterReadsAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or WebSocketException)
        {
            // The connection or the session went meanwhile. Nobody is left to tell.
            return;
        }

        await SendHandlerAckAsync(session, seq).ConfigureAwait(false);
    }

    // Tiny out-of-band frame that closes the round-trip for a handler the client tagged
    // with a `seq`. Lets the browser's pending-action bar (rask.js) clear without the
    // server having to emit a render — the dedup path produces no frame, so the ack is
    // the client's only signal that a no-op click was processed. Best-effort: a missed
    // ack (socket closing, cancellation) is covered by the client's hard-timeout backstop.
    private static async Task SendHandlerAckAsync(LiveSession session, long seq)
    {
        // Formatted straight to UTF-8 in a rented buffer — the send is awaited before it goes back.
        var buffer = ArrayPool<byte>.Shared.Rent(64);
        try
        {
            await session.SendOutOfBandAsync(buffer.AsMemory(0, WriteHandlerAck(buffer, seq))).ConfigureAwait(false);
        }
        catch
        {
            // Swallow: the client re-syncs on the next ack or its hard-timeout backstop.
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // {"type":"ack","seq":N} — 41 bytes at most (long.MinValue).
    internal static int WriteHandlerAck(Span<byte> destination, long seq)
    {
        System.Text.Unicode.Utf8.TryWrite(destination, CultureInfo.InvariantCulture,
            $"{{\"type\":\"ack\",\"seq\":{seq}}}", out var written);
        return written;
    }

    private static Task DispatchHandlerAsync(
        LiveSession session,
        string handlerId,
        JsonElement root,
        RaskMetrics? metrics,
        TimeSpan handlerTimeout,
        CancellationToken ct) =>
        RunInSessionAsync(
            session,
            "rask.handler.dispatch",
            handlerId,
            token => session.View.TryInvokeHandlerAsync(handlerId, root, session.EventServices, token),
            metrics,
            handlerTimeout,
            lockHeld: false,
            deferRender: false,
            SeqOf(root),
            ct);

    /// <summary>
    ///     The body every dispatch into a session shares: take the session's lock, hold the handler scope so state changes
    ///     coalesce into one render, re-check the route's authorization, run <paramref name="invoke" />, and render with
    ///     whatever navigation or sign-in it asked for.
    /// </summary>
    private static async Task RunInSessionAsync(
        LiveSession session,
        string activityName,
        string? handlerId,
        Func<CancellationToken, ValueTask<bool>> invoke,
        RaskMetrics? metrics,
        TimeSpan handlerTimeout,
        bool lockHeld,
        bool deferRender,
        long seq,
        CancellationToken ct)
    {
        // A batch holds the lock and the handler scope across all of its events (DispatchBatchAsync).
        if (!lockHeld && await EnterSessionAsync(session, seq, ct).ConfigureAwait(false) != Entry.Entered)
        {
            return;
        }

        // The one gate every handler passes through, under the session lock —
        // so the session's services are ambient for exactly the work, and released when it ends.
        using var work = session.EnterWorkScope();
        using var activity = RaskActivity.Source.StartActivity(activityName);
        if (handlerId is not null)
        {
            activity?.SetTag("rask.handler.id", handlerId);
        }

        metrics?.HandlerDispatched();
        var dispatchStart = Stopwatch.GetTimestamp();
        using var handlerCts = HandlerTimeoutSource(handlerTimeout, ct);
        try
        {
            var navigator = session.Services.GetRequiredService<Navigator>();
            var authSignIn = session.Services.GetRequiredService<AuthSignIn>();
            var ticketStore = session.Services.GetRequiredService<IAuthTicketStore>();
            try
            {
                await InvokeHandlerAsync(
                    session, navigator, authSignIn, ticketStore, invoke, deferRender, handlerCts?.Token ?? default, ct)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (handlerCts is not null && handlerCts.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                // The handler timed out and observed CancellationToken, unwinding cleanly. The
                // session survives; record it rather than letting it look like a normal cancellation.
                ReportHandlerTimedOut(metrics, activity, handlerId ?? activityName, handlerTimeout);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ReportHandlerFaulted(session, metrics, activity, handlerId ?? activityName, ex);
            }
        }
        finally
        {
            if (!lockHeld)
            {
                session.InHandlerScope = false;
                ReleaseDispatchLock(session);
                _ = session.DrainRenderRequestedAfterScope();
            }

            metrics?.RecordHandlerDuration(Stopwatch.GetElapsedTime(dispatchStart).TotalMilliseconds);
        }
    }

    private enum Entry
    {
        Entered,

        // The session is gone, or the wait was cancelled with the connection that sent the event.
        Gone,

        // The browser sent the event again on a new connection, and it has run here already (rask-resend.ts).
        Resent,
    }

    // Takes the session's lock and opens the handler scope for the event numbered seq.
    //
    // An event is taken as run HERE, under the lock, rather than when it is read: one read just before its connection
    // died waits on that connection's token and is dropped with it, and the browser's resend is then the one to run.
    private static async ValueTask<Entry> EnterSessionAsync(LiveSession session, long seq, CancellationToken ct)
    {
        if (session.IsDisposed)
        {
            return Entry.Gone;
        }

        try
        {
            await session.Lock.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Entry.Gone;
        }

        // Disposed while this waited behind the handler before it: there is no page left to run a handler of.
        if (session.IsDisposed)
        {
            session.Lock.Release();
            return Entry.Gone;
        }

        if (!session.FirstSight(seq))
        {
            session.Lock.Release();
            return Entry.Resent;
        }

        session.InHandlerScope = true;
        return Entry.Entered;
    }

    // A session disposed under the handler that holds this lock keeps the lock itself (LiveSession.Dispose), so
    // whatever queued behind the handler is woken here and leaves.
    private static void ReleaseDispatchLock(LiveSession session) => session.Lock.Release();

    // Action timeout: cancel the dispatch's CancellationToken after handlerTimeout (linked to
    // the socket so a close cancels it too). A handler that threads CancellationToken into its
    // async work unwinds cooperatively; one that ignores it can't be force-aborted (the timeout is
    // still logged + metered). Null when the timeout is disabled, so the default path allocates nothing.
    private static CancellationTokenSource? HandlerTimeoutSource(TimeSpan handlerTimeout, CancellationToken ct)
    {
        if (handlerTimeout <= TimeSpan.Zero)
        {
            return null;
        }

        var handlerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        handlerCts.CancelAfter(handlerTimeout);
        return handlerCts;
    }

    /// <summary>Runs one handler inside the navigator's and the sign-in's handler scopes, then renders.</summary>
    /// <remarks>
    ///     Called once per dispatched event, so its state machine comes from a pool rather than the heap.
    /// </remarks>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    private static async ValueTask InvokeHandlerAsync(
        LiveSession session,
        Navigator navigator,
        AuthSignIn authSignIn,
        IAuthTicketStore ticketStore,
        Func<CancellationToken, ValueTask<bool>> invoke,
        bool deferRender,
        CancellationToken dispatchToken,
        CancellationToken ct)
    {
        using (navigator.EnterHandler())
        using (authSignIn.EnterHandler())
        {
            // Re-check route authorization for the *current* principal before running the
            // handler. A user whose access was revoked mid-session (signed out elsewhere,
            // role removed, cookie expired and re-resolved on a reconnect) must not get to
            // fire a server-side handler on a page they can no longer view. When the guard
            // no longer passes, skip the handler entirely and let EnforceAuthAndRenderAsync
            // re-evaluate and ship the challenge/forbid redirect.
            // Asked at every event, with no window in which one is taken on trust: as a request through the app's
            // auth middleware would be.
            // The events of one frame are one request, and ask once between them.
            // A batch that has run on for longer than a pushed render trusts an answer asks again.
            if (session.WhoAnswered != WhoAnswer.GivenToBatch || AskedLongAgo(session))
            {
                if (!await TryAskWhoAsync(session, "the event", ct).ConfigureAwait(false))
                {
                    return;
                }

                if (session.WhoAnswered == WhoAnswer.OwedToBatch)
                {
                    session.WhoAnswered = WhoAnswer.GivenToBatch;
                }
            }

            if (session.SignInEnded || !await IsCurrentRouteAuthorizedAsync(session).ConfigureAwait(false))
            {
                await EnforceAuthAndRenderAsync(session, null, false).ConfigureAwait(false);
                return;
            }

            if (!await invoke(dispatchToken).ConfigureAwait(false))
            {
                return;
            }

            // A sign-in is not sent back to the sign-in page.
            var signIn = authSignIn.IsPending ? await SignInPlaceOfAsync(session).ConfigureAwait(false) : null;
            var authInstruction = TakeNavigation(
                session, navigator, authSignIn, ticketStore, signIn, out var historyUrl, out var historyReplace);

            if (IsLeftByThePost(session, navigator, isLast: !deferRender, historyUrl, authInstruction))
            {
                return;
            }

            // More of a batch follows, and this handler asked the browser to go nowhere: its render is left to the
            // one the batch makes later. A navigation or a sign-in is sent now, as it always was.
            if (deferRender && authInstruction is null && historyUrl is null)
            {
                session.OweRender();
                return;
            }

            await EnforceAuthAndRenderAsync(session, historyUrl, historyReplace, authInstruction).ConfigureAwait(false);
            session.SuppressEventsUntilReconnect |= authInstruction is not null;
        }
    }

    // The live handler's sign-in, sign-out and tenant choice, handed to the browser as a ticket it redeems.
    private static void AddSignInRelay(IServiceCollection services)
    {
        // A sign-in with the app's own token needs somewhere to write it: the session cookie AddRaskCookieSession keeps,
        // which may be registered after AddRask, so asked for when a session is built. So may a tenant choice, mapped
        // once the app is built (MapRaskTenantChoice).
        services.TryAddSingleton<TenantChoices>();
        services.TryAddSingleton<Rask.Data.ITenantChoiceRules>(static sp => sp.GetRequiredService<TenantChoices>());
        // The tenant a choice's cookie keeps, read back on every request; it runs every other transformation first.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IClaimsTransformation, TenantChoiceClaims>());
        services.AddScoped(static sp => new AuthSignIn
        {
            KeepsTokens = sp.GetService<CookieSession>() is not null,
            ChoosesTenants = sp.GetService<TenantChoices>()?.IsMapped == true,
        });
        services.AddScoped<IAuthSignIn>(sp => sp.GetRequiredService<AuthSignIn>());
        services.AddSingleton<IAuthTicketStore, AuthTicketStore>();
    }

    // Where the handler asked to go: a sign-in/out it started, or else a NavigateTo.
    private static AuthInstruction? TakeNavigation(
        LiveSession session,
        Navigator navigator,
        AuthSignIn authSignIn,
        IAuthTicketStore ticketStore,
        SignInPlace? signIn,
        out string? historyUrl,
        out bool historyReplace)
    {
        historyUrl = null;
        historyReplace = false;
        AuthInstruction? authInstruction = null;

        if (signIn is not null && authSignIn.TryConsume(out var pending))
        {
            var safeReturn = AuthReturnUrl.For(pending.Action, pending.ReturnUrl, signIn.Path, session.Services.GetService<RouteState>());
            var ticketId = ticketStore.Issue(
                pending.Action,
                pending.Principal,
                pending.Scheme,
                session.Id,
                pending.Persistent,
                pending.Token,
                pending.TenantPick);

            // A token's user is known only once the app's own scheme reads the cookie, so the page is loaded again
            // under it rather than this session being reattached to a principal Rask cannot expect. So is a tenant the
            // app's own sign-in now keeps: every page of it is drawn again in that tenant.
            authInstruction = new AuthInstruction(ticketId, safeReturn)
            {
                LoadsPage = pending.Token is not null || pending.TenantPick is not null,
            };

            // Do NOT navigate routeState here. Setting it to the destination now would
            // mount the destination page under the PRE-SignIn principal — SessionUserProvider
            // is only re-seeded on the reconnect handshake — so its Mount would load
            // data for the old identity/tenant, and the reconnect re-renders without
            // remounting (children reconcile by (Type, position), not Key), leaving that
            // data stale. Park the returnUrl; the hello handler applies it once the reconnect
            // carries the new cookie, so the page mounts fresh under the new identity. The
            // client's URL bar still updates immediately via historyUrl below (the separate
            // history.replace field), behind the "Authenticating…" overlay.
            session.PendingAuthNavigation = safeReturn;
            historyUrl = safeReturn;
            historyReplace = true;
        }

        if (authInstruction is null)
        {
            navigator.FollowPages();
        }

        if (navigator.TryConsumeHistory(out var url, out var replace) && authInstruction is null)
        {
            historyUrl = url;
            historyReplace = replace;
        }

        return authInstruction;
    }

    private static void ReportHandlerTimedOut(RaskMetrics? metrics, Activity? activity, string handler, TimeSpan handlerTimeout)
    {
        metrics?.HandlerTimedOut();
        activity?.SetStatus(ActivityStatusCode.Error, "handler timed out");
        RaskDiagnostics.Report(
            RaskLogLevel.Warning, "Rask.Live",
            $"Rask Live handler '{handler}' cancelled after HandlerTimeout ({handlerTimeout})");
    }

    private static void ReportHandlerFaulted(
        LiveSession session, RaskMetrics? metrics, Activity? activity, string handler, Exception ex)
    {
        // A shutdown that outlasts its drain budget disposes a session whose handler is still running. The
        // handler then returns into a session with no services left to render with: it did not throw, and there
        // is nobody to send a render to.
        if (ex is ObjectDisposedException && session.IsDisposed)
        {
            return;
        }

        metrics?.HandlerFaulted();
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        RaskDiagnostics.Report(RaskLogLevel.Error, "Rask.Live", $"Rask Live handler '{handler}' threw", ex);
    }

    internal static async Task SendSessionUnknownAsync(WebSocket ws, CancellationToken ct)
    {
        try
        {
            await ws.SendAsync(SessionUnknownPayload, WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }
        catch
        {
            // Best effort: a client that cannot hear "session unknown" reconnects from scratch anyway.
        }
    }

    /// <summary>
    ///     Opens a resume record and builds a new session around it, or returns <c>null</c> and lets the
    ///     caller fall back to telling the client its session is gone.
    /// </summary>
    /// <remarks>
    ///     The rebuilt session is an ordinary new session in every respect — new id, new DI scope, new
    ///     tree, and a capacity slot taken through the same atomic reservation a GET uses. That last part
    ///     matters more than it looks: a deploy hands every connected client a record at once, so the
    ///     reconnect storm that follows must shed against <c>MaxSessions</c> exactly like fresh traffic
    ///     rather than walking straight past the cap.
    /// </remarks>
    private static LiveSession? TryResumeSession(
        string sessionId,
        string token,
        ClaimsPrincipal user,
        SessionResumeSupport resume,
        LiveSessionStore store,
        RaskMetrics? metrics,
        RaskRootSelector selector)
    {
        if (resume.Protector is not { } protector)
        {
            return null;
        }

        if (!protector.TryUnprotectFor(sessionId, token, user, out var record, out var rejection))
        {
            metrics?.ResumeRejected(rejection.ToString().ToLowerInvariant());
            return null;
        }

        // Split BEFORE the session is created: the path is what says which application this record
        // belongs to, and building the wrong root here is the failure this selector exists to stop.
        var (path, query) = SplitUrl(record.Url);

        // A devtools panel is opened per request, never rebuilt from a record: the reload this forces is a GET, and the
        // GET asks who may open it.
        if (!selector.CanResume(path))
        {
            metrics?.ResumeRejected("devtools");
            return null;
        }

        var session = store.TryCreate(selector.FactoryFor(path));
        if (session is null)
        {
            metrics?.ResumeRejected("atcapacity");
            return null;
        }

        // Seed the route and the declared state BEFORE the first render, so the page builds against them
        // rather than rendering a default and then correcting itself in a second frame the user would see.
        BindToApplication(session, selector, path);
        var routeState = session.Services.GetRequiredService<RouteState>();
        routeState.Path = path;
        routeState.Query = query;
        session.Services.GetRequiredService<PersistentState>().Restore(record.Entries);

        metrics?.SessionResumed();
        return session;
    }


    // Ties a new session to the application on this host that owns the path it was opened at (#1094): its live
    // navigations and its Router resolve against that application's route table, and a navigation to a path
    // another application owns becomes a real page load (see NavigateAcrossApplicationsAsync). Both ways a
    // session is born — the GET and a resume — come through here, so they cannot disagree.
    internal static void BindToApplication(LiveSession session, RaskRootSelector selector, string path)
    {
        session.Services.GetRequiredService<RouteState>().Table = selector.TableFor(path);
        session.OwnsPath = other => selector.SameApplication(path, other);
        session.TableFor = selector.TableFor;
        session.Resumable = selector.CanResume;
    }

    // When the session's route has moved to a path another application on this host owns, tells the client to
    // load that URL as a page, so its GET builds the root that application renders with. Returns whether it did.
    // Rendering the path in place would show another application's pages inside this one's document — or, now
    // that the table is scoped, this application's not-found page for a URL that does exist.
    private static async Task<bool> NavigateAcrossApplicationsAsync(LiveSession session, bool replace)
    {
        var routeState = session.Services.GetRequiredService<RouteState>();
        if (session.OwnsPath is not { } owns || owns(routeState.Path))
        {
            return false;
        }

        // The path came from the client's navigate frame or the app's own navigation; either way it must stay on
        // this origin once the client hands it to location.
        var url = LocalUrl.Sanitize(QueryString.Build(routeState.Path, routeState.Query));
        await session.SendOutOfBandAsync(LocationFrame(url, replace, outside: false)).ConfigureAwait(false);

        // The browser is leaving this page. The route change asked for a render in scope; drained after the dispatch, it
        // would paint the other application's URL into this one's tree on its way out.
        session.DiscardPendingRender();
        return true;
    }

    // Sends the browser to a page of this site the app does not render (Go.Out): the address as written, loaded
    // as a page. Nothing more is rendered for this one — the reader is on their way out of it. replace: a hook asked,
    // so the page that asked is not a place to go back to.
    private static async Task<bool> LeaveTheApplicationAsync(LiveSession session, Navigator navigator, bool replace = false)
    {
        if (!navigator.TryConsumeExit(out var exit))
        {
            return false;
        }

        session.LeaveOnAttach(new LeavingFor(LocalUrl.Sanitize(exit), replace));
        await LeaveIfOwedAsync(session).ConfigureAwait(false);
        session.DiscardPendingRender();
        return true;
    }

    // Tells the open connection to load the page outside the app the session owes it. With none open — the hook went
    // out after the first response and before the hello — it stays owed, and the attach tells it first.
    private static async Task<bool> LeaveIfOwedAsync(LiveSession session)
    {
        if (session.TakeUndeliveredExit() is not { } exit)
        {
            return false;
        }

        if (!await session.SendOutOfBandAsync(LocationFrame(exit.Url, exit.Replace, outside: true)).ConfigureAwait(false))
        {
            session.GiveBackUndeliveredExit(exit);

            // A connection that attached in between has already looked, and will not look again.
            if (session.HasOpenTransport)
            {
                return await LeaveIfOwedAsync(session).ConfigureAwait(false);
            }
        }

        return true;
    }

    private static byte[] LocationFrame(string url, bool replace, bool outside)
    {
        var buffer = new ArrayBufferWriter<byte>(64 + url.Length);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "location"u8);
            writer.WriteString("url"u8, url);
            writer.WriteBoolean("replace"u8, replace);
            if (outside)
            {
                writer.WriteBoolean("outside"u8, true);
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void HandleJsResult(LiveSession session, JsonElement root)
    {
        // Expected payload: { type: "jsResult", id: <long>, success: <bool>,
        //                     result?: <any-json>, error?: <string> }
        // Repackage as the [taskId, success, result|error] triple that
        // JSRuntime.EndInvokeJS(string) expects.
        if (!root.TryGetProperty("id", out var idEl)
            || idEl.ValueKind != JsonValueKind.Number
            || !idEl.TryGetInt64(out var taskId))
        {
            return;
        }

        var success = root.TryGetProperty("success", out var sEl) && sEl.ValueKind == JsonValueKind.True;

        var runtime = session.Services.GetService<RaskJSRuntime>();
        if (runtime is null)
        {
            return;
        }

        session.Asked.Answered(taskId);
        using var stream = new MemoryStream(128);
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartArray();
            w.WriteNumberValue(taskId);
            w.WriteBooleanValue(success);
            if (success)
            {
                if (root.TryGetProperty("result", out var resEl))
                {
                    resEl.WriteTo(w);
                }
                else
                {
                    w.WriteNullValue();
                }
            }
            else
            {
                w.WriteStringValue(
                    root.TryGetProperty("error", out var errEl) && errEl.ValueKind == JsonValueKind.String
                        ? errEl.GetString()
                        : "JS invocation failed");
            }

            w.WriteEndArray();
        }

        try
        {
            DotNetDispatcher.EndInvokeJS(runtime, Encoding.UTF8.GetString(stream.ToArray()));
        }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error, "Rask.Live", $"Rask jsResult dispatch for taskId={taskId} threw", ex);
        }
    }

    // A page is never framed by another site (clickjacking a signed-in user into a click they did not mean) and
    // never sniffed into another type. Added only where the app has not set its own, so middleware that runs
    // earlier — an app meant to be embedded, a full CSP — keeps the last word.
    internal static void ApplyPageSecurityHeaders(IHeaderDictionary headers)
    {
        headers.TryAdd("X-Frame-Options", "SAMEORIGIN");
        headers.TryAdd("Content-Security-Policy", "frame-ancestors 'self'");
        headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
        headers.TryAdd("X-Content-Type-Options", "nosniff");
    }

    private static void HandleDotNetInvoke(LiveSession session, JsonElement root)
    {
        // Expected payload: { type: "dotNetInvoke", callId: <string>,
        //                     assemblyName: <string>, methodIdentifier: <string>,
        //                     dotNetObjectId?: <long>, argsJson: <string> }
        var assemblyName = root.TryGetProperty("assemblyName", out var aEl) && aEl.ValueKind == JsonValueKind.String
            ? aEl.GetString()
            : null;
        var methodIdentifier = root.TryGetProperty("methodIdentifier", out var mEl)
                               && mEl.ValueKind == JsonValueKind.String
            ? mEl.GetString()
            : null;
        if (methodIdentifier is null)
        {
            return;
        }

        long dotNetObjectId = 0;
        if (root.TryGetProperty("dotNetObjectId", out var oEl) && oEl.ValueKind == JsonValueKind.Number)
        {
            oEl.TryGetInt64(out dotNetObjectId);
        }

        var callId = root.TryGetProperty("callId", out var cEl) && cEl.ValueKind == JsonValueKind.String
            ? cEl.GetString()
            : null;
        var argsJson = root.TryGetProperty("argsJson", out var argEl) && argEl.ValueKind == JsonValueKind.String
            ? argEl.GetString() ?? "[]"
            : "[]";

        var runtime = session.Services.GetService<RaskJSRuntime>();
        if (runtime is null)
        {
            return;
        }

        var invocationInfo = new DotNetInvocationInfo(assemblyName, methodIdentifier, dotNetObjectId, callId);

        // A call into the server is an act, like a handler: it is made for the user as they are now, or not made.
        var may = MayActInlineAsync(session);
        if (!may.IsCompletedSuccessfully)
        {
            _ = InvokeDotNetOnceAskedAsync(may, runtime, invocationInfo, argsJson);
        }
        else if (may.Result)
        {
            InvokeDotNet(runtime, invocationInfo, argsJson);
        }
    }

    private static async Task InvokeDotNetOnceAskedAsync(
        ValueTask<bool> may, RaskJSRuntime runtime, DotNetInvocationInfo invocation, string argsJson)
    {
        if (await may.ConfigureAwait(false))
        {
            InvokeDotNet(runtime, invocation, argsJson);
        }
    }

    private static void InvokeDotNet(RaskJSRuntime runtime, DotNetInvocationInfo invocation, string argsJson)
    {
        try
        {
            // Names this session as the caller, so a framework callback registry answers only ids its own
            // session registered — a static [JSInvokable] is otherwise reachable from every socket.
            using var caller = JsCaller.Enter(runtime);
            DotNetDispatcher.BeginInvokeDotNet(runtime, invocation, argsJson);
        }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error, "Rask.Live",
                $"Rask dotNetInvoke '{invocation.AssemblyName}.{invocation.MethodIdentifier}' threw", ex);
        }
    }

    private static async Task HandleNavigateAsync(
        LiveSession session, string navPath, string navQueryString, bool replace, CancellationToken ct)
    {
        var fullUrl = navPath;
        if (!string.IsNullOrEmpty(navQueryString))
        {
            fullUrl += navQueryString.StartsWith('?') ? navQueryString : "?" + navQueryString;
        }

        await session.Lock.WaitAsync(ct).ConfigureAwait(false);
        session.InHandlerScope = true;
        try
        {
            // A navigation mounts a page just as a handler does, so it asks first, and moves nowhere unanswered.
            // The tenant resolver is asked as the route moves, below: it may read the address.
            if (!await TryAskWhoAsync(session, "the navigation", ct, tenantToo: false).ConfigureAwait(false))
            {
                return;
            }

            var routeState = session.Services.GetRequiredService<RouteState>();
            var from = (routeState.Path, routeState.Query);
            session.Services.GetRequiredService<Navigator>().EventBegins();
            routeState.Path = navPath;
            routeState.Query = QueryString.Parse(navQueryString);

            try
            {
                // An address that did not move asked nobody.
                if (string.Equals(from.Path, routeState.Path, StringComparison.Ordinal) && ReferenceEquals(from.Query, routeState.Query))
                {
                    session.AskTenantAgain();
                }

                // And the page it mounts may send the reader on, as it may from a handler or the first request.
                using var navigating = session.Services.GetRequiredService<Navigator>().EnterHandler(goesOn: true);
                await EnforceAuthAndRenderAsync(session, fullUrl, replace).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                RaskDiagnostics.Report(
                    RaskLogLevel.Error, "Rask.Live", $"Rask Live navigate '{navPath}' threw", ex);
            }
        }
        finally
        {
            session.InHandlerScope = false;
            session.Lock.Release();
            _ = session.DrainRenderRequestedAfterScope();
        }
    }

    /// <summary>
    ///     Makes the navigation a lifecycle hook asked for when no dispatch was waiting for it: the route moves under
    ///     the session's lock, and the destination is rendered behind its guard in place of the page that asked.
    /// </summary>
    internal static async Task NavigateFromHookAsync(LiveSession session, Action navigate)
    {
        if (session.IsDisposed)
        {
            return;
        }

        await session.Lock.WaitAsync().ConfigureAwait(false);

        // Disposed while this waited its turn: the page that asked to move is gone.
        if (session.IsDisposed)
        {
            session.Lock.Release();
            return;
        }

        session.InHandlerScope = true;
        try
        {
            using var work = session.EnterWorkScope();
            var navigator = session.Services.GetRequiredService<Navigator>();
            using var navigating = navigator.EnterHandler(goesOn: true);
            if (!await TryAskWhoAsync(session, "the navigation", CancellationToken.None).ConfigureAwait(false))
            {
                return;
            }

            navigate();
            if (navigator.TryConsumeHistory(out var url, out _))
            {
                await EnforceAuthAndRenderAsync(session, url, replace: true).ConfigureAwait(false);
            }
            else
            {
                await LeaveTheApplicationAsync(session, navigator, replace: true).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !session.IsDisposed)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error, "Rask.Live", "Rask Live navigation from a lifecycle hook threw", ex);
        }
        finally
        {
            session.InHandlerScope = false;
            ReleaseDispatchLock(session);
            _ = session.DrainRenderRequestedAfterScope();
        }
    }

    // Evaluates the route guard for the session's current route + principal. Returns true when the
    // route resolves and the guard allows it, or when no route resolves (nothing to gate — e.g. a
    // NotFound page); false when the guard would challenge/forbid. Used to gate handler dispatch.
    private static async Task<bool> IsCurrentRouteAuthorizedAsync(LiveSession session)
    {
        var routeState = session.Services.GetRequiredService<RouteState>();
        if (!session.Routes.TryResolve(routeState.CurrentTable, routeState.RoutePath, out var chain))
        {
            return true;
        }

        var user = session.Services.GetRequiredService<SessionUserProvider>().Current;
        var result = await RouteAuthorizationGuard
            .Evaluate(session.Services, chain, user)
            .ConfigureAwait(false);

        // A page already drawn as forbidden shows only its layouts, whose handlers its person may still use.
        return result.Outcome == RouteAuthorizationOutcome.Allow
               || (result.Outcome == RouteAuthorizationOutcome.Forbid && routeState.Forbidden == result.FailedOnPage);
    }

    // arriving: the render mounts a page nobody asked for by address — a sign-in's return page on its
    // reconnect. A render that carries an address is always one.
    private static async Task EnforceAuthAndRenderAsync(
        LiveSession session,
        string? historyUrl,
        bool replace,
        AuthInstruction? auth = null,
        bool arriving = false,
        bool settle = true)
    {
        var navigator = session.Services.GetRequiredService<Navigator>();
        if (auth is null && await LeaveTheApplicationAsync(session, navigator).ConfigureAwait(false))
        {
            return;
        }

        // When emitting an auth instruction, skip route auth re-eval: the cookie hasn't
        // landed yet on this WS, so the SessionUserProvider still holds the pre-SignIn
        // principal. The post-reconnect render does the real check with the new identity.
        if (auth is null)
        {
            // A path another application on this host owns is not this session's to render at all (#1094).
            if (await NavigateAcrossApplicationsAsync(session, replace).ConfigureAwait(false))
            {
                return;
            }

            if (await RedirectUnauthorizedRouteAsync(session).ConfigureAwait(false) is { } redirect)
            {
                if (redirect.AsPage)
                {
                    await LeaveForAsync(session, redirect).ConfigureAwait(false);
                    return;
                }

                historyUrl = redirect.Url;
                replace = true;
            }
        }

        // A frame that carries a navigation sends its page at once, and its loads follow as frames of their own.
        // A sign-in's frame carries none: its page mounts on the reconnect.
        arriving = auth is null && (arriving || historyUrl is not null);
        await session.RenderAndSendCoalescingAsync(historyUrl, replace, auth, arriving, settle).ConfigureAwait(false);

        if (auth is null)
        {
            await FollowThePageAsync(session, navigator, historyUrl, replace, arriving).ConfigureAwait(false);
        }
    }

    // What the page just rendered asked for in place of being shown. One that navigated as it mounted had its
    // frame withheld: its destination is rendered instead, under that route's own guard, and is the address the
    // reader gets — the live form of the first request's 302. A navigation a newer one replaced is followed by
    // nothing.
    private static async Task FollowThePageAsync(
        LiveSession session, Navigator navigator, string? historyUrl, bool replace, bool arriving)
    {
        if (arriving && session.ArrivalSuperseded)
        {
            // The render the route's move asked for is the newer navigation's to make.
            session.DiscardPendingRender();
            return;
        }

        if (await LeaveTheApplicationAsync(session, navigator).ConfigureAwait(false))
        {
            return;
        }

        if (navigator.TryConsumeRedirect(out var redirectUrl, out var redirectReplace))
        {
            // With no address of its own, an arriving render is of the page the browser already names — a
            // sign-in's return page, one rebuilt from a resume record — so where it sends on replaces it.
            await EnforceAuthAndRenderAsync(session, redirectUrl, historyUrl is null ? redirectReplace || arriving : replace)
                .ConfigureAwait(false);
        }
    }

    // Points the session's route at the guard's redirect when its principal may not see the page it is on; null
    // when the page is allowed. One outside the app moves nothing: the browser loads it as a page.
    private static async Task<GuardRedirect?> RedirectUnauthorizedRouteAsync(LiveSession session)
    {
        var routeState = session.Services.GetRequiredService<RouteState>();
        var guard = await GuardRouteAsync(session, routeState.Path, routeState.Query).ConfigureAwait(false);

        // A signed-in person the route forbids stays on it: the router draws its layouts and the forbidden sentence
        // in place of the page. Set here, where the caller is about to render, and not where the guard is only asked.
        routeState.Forbidden = guard.Forbidden;
        if (guard.Redirect is not { } redirect)
        {
            return null;
        }

        if (!redirect.AsPage)
        {
            redirect.ApplyTo(routeState);
        }

        return redirect;
    }

    // Sends the browser to a guard's redirect the app has no page for, in place of the page it is on. Nothing more is
    // rendered for this one: the reader is on their way out of it.
    private static async Task LeaveForAsync(LiveSession session, GuardRedirect redirect)
    {
        await session.SendOutOfBandAsync(LocationFrame(LocalUrl.Sanitize(redirect.Url), replace: true, redirect.Outside))
            .ConfigureAwait(false);
        session.DiscardPendingRender();
    }

    // Where the guard sends the session's principal instead of a route — null when it may see the page, or the path
    // resolves to nothing (a NotFound page has nothing to gate) — and the page of it a signed-in principal may not
    // open (Forbidden), which stays on the route as the forbidden sentence. Moves nothing: moving the route asks for
    // a render, so a caller has to know the answer before it moves it. A session whose sign-in ended is sent to the
    // sign-in page whatever the page, once (SignInAgainAsync).
    private static async Task<(GuardRedirect? Redirect, Type? Forbidden)> GuardRouteAsync(
        LiveSession session, string path, Rask.Core.Routing.IQueryCollection query)
    {
        if (session.SignInEnded && await SignInAgainAsync(session, path, query).ConfigureAwait(false) is { } signIn)
        {
            return (signIn, null);
        }

        var routeState = session.Services.GetRequiredService<RouteState>();
        if (!session.Routes.TryResolve(routeState.CurrentTable, routeState.RoutePathOf(path), out var chain))
        {
            return (null, null);
        }

        // Wherever the guard sends the reader keeps the language of the page they asked for (UrlLanguages.Keep).
        var user = session.Services.GetRequiredService<SessionUserProvider>().Current;
        var result = await RouteAuthorizationGuard.Evaluate(session.Services, chain, user).ConfigureAwait(false);
        return result.Outcome switch
        {
            RouteAuthorizationOutcome.Allow => (null, null),
            RouteAuthorizationOutcome.Forbid => (null, result.FailedOnPage),
            RouteAuthorizationOutcome.Redirect => (GuardRedirect.To(InLanguageOf(routeState, path, LocalUrl.Sanitize(result.RedirectTo))), null),
            _ => (ToSignIn(session, await SignInPlaceOfAsync(session).ConfigureAwait(false), path, query), null),
        };
    }

    // url, a page of this app, in the language of the page at address — unchanged when the session keeps languages
    // out of its URLs.
    private static string InLanguageOf(RouteState route, string address, string url) =>
        route.Languages?.Keep(address, url) ?? url;

    // AsPage: an address this application does not render, loaded as a page rather than routed — another
    // application's on this mapping, or (Outside) the host site's beside it, its address used as written.
    private readonly record struct GuardRedirect(string Path, string Query, bool AsPage = false, bool Outside = false)
    {
        public string Url => Path + Query;

        /// <summary>A page of this app, written as one address.</summary>
        public static GuardRedirect To(string url) =>
            url.IndexOf('?', StringComparison.Ordinal) is var at and >= 0 ? new(url[..at], url[at..]) : new(url, "");

        public void ApplyTo(RouteState routeState)
        {
            routeState.Path = Path;
            routeState.Query = Query.Length == 0 ? QueryCollection.Empty : QueryString.Parse(Query);
        }
    }

    private static (string Path, QueryCollection Query) SplitUrl(string url)
    {
        var idx = url.IndexOf('?');
        if (idx < 0)
        {
            return (url, QueryCollection.Empty);
        }

        var path = url[..idx];
        var query = QueryString.Parse(url[idx..]);
        return (path, query);
    }

    // True when the request carries no Origin/Referer (same-origin fetches may omit Origin — the
    // ticket secrecy covers those) or one whose host matches the request's own host. Host only, for the
    // reason SameOrigin gives; here the single-use session-bound ticket is the real authority (see
    // RedeemAuthTicketAsync), so a host-only check is the right belt-and-braces. The rule itself is
    // shared (src/Rask.Hosting.Shared/SameOrigin.cs) with the packages that cannot reference this assembly.
    internal static bool IsSameOrigin(HttpRequest request) => SameOrigin.Allows(request);

    // Binds an id-addressed endpoint (upload / download) to the principal that owns the live
    // session. The {sessionId} in the URL is the only thing tying the request to a session, so a
    // leaked id must not let a *different* signed-in user drive a victim's session. An anonymous
    // session is matched by anyone — the unguessable sessionId is the only authority then (the same
    // posture the WS handshake takes); an authenticated session requires the request to carry the
    // same authenticated identity.
    //
    // A signed-in principal with neither a NameIdentifier nor a Name claim has nothing to compare, and matches nobody
    // (#1102). Comparing two such keys used to compare null with null, which is equal, so ANY keyless user passed as
    // the owner of ANY other keyless user's session. Refused instead, and said once, because the app's sign-in is
    // what has to change: a session whose owner carries no key cannot be reattached even by its owner, so its tab
    // reloads on every reconnect until the principal gets one. Not by what else the sign-in says, as its resume record
    // is (ReaderBinding says why).
    internal static bool SameSessionUser(ClaimsPrincipal request, ClaimsPrincipal owner)
    {
        if (owner.Identity?.IsAuthenticated != true)
        {
            return true;
        }

        if (request.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        if (UserKey(owner) is not { } ownerKey || UserKey(request) is not { } requestKey)
        {
            ReportKeylessPrincipalOnce();
            return false;
        }

        return string.Equals(requestKey, ownerKey, StringComparison.Ordinal);
    }

    private static int _keylessPrincipalReported;

    private static void ReportKeylessPrincipalOnce()
    {
        if (Interlocked.Exchange(ref _keylessPrincipalReported, 1) == 0)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Warning, "Rask.Live",
                "A signed-in user has neither a NameIdentifier nor a Name claim, so Rask cannot tell whether a "
                + "reconnect, an upload or a download comes from the same user, and refuses it: the page reloads "
                + "on every reconnect. Add a ClaimTypes.NameIdentifier (or ClaimTypes.Name) claim when signing in.");
        }
    }

    /// <summary>Lets a test see the one-time keyless-principal warning again.</summary>
    internal static void ResetKeylessPrincipalReportForTests() => Interlocked.Exchange(ref _keylessPrincipalReported, 0);

    /// <summary>Whether <paramref name="request" /> comes from the user <paramref name="session" /> belongs to.</summary>
    /// <remarks>
    ///     <see cref="SameSessionUser" /> against the session's principal — and, once that principal has been cleared,
    ///     against the last user it held. A session whose user was signed out has nobody to compare with, and still
    ///     holds everything it mounted for them: it is its former user's or nobody's, never the next signed-in
    ///     holder of its id.
    /// </remarks>
    internal static bool MayDrive(ClaimsPrincipal request, LiveSession session)
    {
        var users = session.Services.GetRequiredService<SessionUserProvider>();
        if (!SameSessionUser(request, users.Current))
        {
            return false;
        }

        return users.Current.Identity?.IsAuthenticated == true
               || request.Identity?.IsAuthenticated != true
               || users.LastSignedIn is not { } former
               || SameSessionUser(request, former);
    }

    // Whether a hello's principal may attach to a session that already exists (#1075). The owner may,
    // under the same rule the upload and download endpoints apply. So may the one principal an auth
    // handoff in flight is waiting for: that reconnect is the whole point of the handoff, and it arrives
    // as the redeemed identity (sign-in) or as nobody (sign-out) while the session still holds the old
    // one. Strict in both directions: a sign-out admits an anonymous reconnect, never some other user.
    internal static bool MayAttach(ClaimsPrincipal request, LiveSession session)
    {
        if (MayDrive(request, session))
        {
            return true;
        }

        return session.PendingAuthHandoff is { } expected
               && (expected.Identity?.IsAuthenticated == true
                   ? SameSessionUser(request, expected)
                   : request.Identity?.IsAuthenticated != true);
    }

    /// <summary>Who a principal is to a live session: its NameIdentifier, or its Name when it has none.</summary>
    internal static string? UserKey(ClaimsPrincipal user) =>
        NullIfEmpty(user.FindFirst(ClaimTypes.NameIdentifier)?.Value) ?? NullIfEmpty(user.Identity?.Name);

    // An empty id names nobody, and two of them not the same one.
    private static string? NullIfEmpty(string? said) => string.IsNullOrEmpty(said) ? null : said;

    private static async Task<string> ResolveAuthSchemeAsync(IServiceProvider services, string? explicitScheme)
    {
        if (!string.IsNullOrEmpty(explicitScheme))
        {
            return explicitScheme;
        }

        var provider = services.GetService<IAuthenticationSchemeProvider>();
        if (provider is not null)
        {
            var resolved = await provider.GetDefaultSignInSchemeAsync().ConfigureAwait(false);
            if (resolved is not null)
            {
                return resolved.Name;
            }
        }

        return CookieAuthenticationDefaults.AuthenticationScheme;
    }

    // Local-redirect only — shared with the client route-guard and WASM login flows via
    // Rask.Core's LocalUrl.Sanitize (single source of truth for the IsLocalUrl rule).
    internal static string SanitizeReturnUrl(string? returnUrl) => LocalUrl.Sanitize(returnUrl);

    // Reduce a client-supplied upload filename to a safe display leaf: drop any directory
    // components (both '/' and '\' separators, whatever the host OS), strip control characters
    // and NUL, cap the length, and fall back to a generic name when nothing usable remains. The
    // staged file is always written to a server-generated token path (never the name), so this is
    // defense-in-depth — the returned `name` is still attacker-controlled and hosts must
    // HTML-encode it before display (use Text / element children, never Raw).
    internal static string SanitizeUploadFileName(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return "file";
        }

        // Take the segment after the last separator — handles "../../x", "C:\x", "a/b/c".
        var lastSeparator = fileName.AsSpan().LastIndexOfAny('/', '\\');
        var leaf = lastSeparator >= 0 ? fileName[(lastSeparator + 1)..] : fileName;

        var sb = new StringBuilder(leaf.Length);
        foreach (var ch in leaf)
        {
            if (!char.IsControl(ch))
            {
                sb.Append(ch);
            }

            if (sb.Length >= 255)
            {
                break;
            }
        }

        var cleaned = sb.ToString().Trim();
        return cleaned.Length == 0 || cleaned is "." or ".." ? "file" : cleaned;
    }

    /// <summary>
    ///     Serves a single per-component scoped asset by its content hash. The hash and
    ///     extension are validated by routing pattern + a hex/length check here; on miss,
    ///     returns 404 (never exposes registered hashes). On hit, emits content-addressed
    ///     <c>Cache-Control: public, max-age=31536000, immutable</c>: the URL changes when
    ///     the bytes change, so the browser can hold the cached entry forever.
    /// </summary>
    internal static Task ServeAssetAsync(HttpContext ctx, AssetKind kind)
    {
        var hash = ctx.Request.RouteValues["hash"] as string;
        if (!ScopedAssetBundle.IsContentHash(hash))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        var bytes = ScopedAssetRegistry.GetByHash(hash, kind);
        if (bytes is null)
        {
            // A plain server app has nothing under _rask/a in its web root, so the miss is a 404. The
            // file is there when this process shares a host with a WebAssembly app — the operator
            // dashboard beside a bundle MapRaskSpa serves — because routing gives this endpoint the
            // bundle's /_rask/a/{hash} requests before static files run, and the bundle's hashes were
            // registered in the browser's runtime, never in this one.
            return ServeWebRootAssetAsync(ctx, hash, kind);
        }

        // Set headers before invoking Results.Bytes so they are present on the response.
        ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Response.Headers.Vary = "Accept-Encoding";

        var contentType = kind == AssetKind.Css
            ? "text/css; charset=utf-8"
            : "text/javascript; charset=utf-8";

        // Negotiate br/gzip. The asset is immutable + content-addressed, so each compressed
        // representation is built once and cached (ScopedAssetCompression). The compressed path sets
        // Content-Encoding + an encoding-suffixed ETag; identity keeps Range support.
        var encoding = ContentEncodingNegotiation.Negotiate(ctx.Request);
        if (encoding is not null
            && ScopedAssetCompression.GetEncoded(hash, kind, encoding) is { } enc)
        {
            ctx.Response.Headers.ContentEncoding = encoding;
            return Results.Bytes(enc.Bytes, contentType,
                    entityTag: new EntityTagHeaderValue(enc.Etag))
                .ExecuteAsync(ctx);
        }

        // Results.Bytes wires ETag → If-None-Match (304), HEAD body suppression, and
        // Range request handling (206/416) when enableRangeProcessing is true.
        return Results.Bytes(
                bytes.Value.Utf8.ToArray(),
                contentType,
                enableRangeProcessing: true,
                entityTag: new EntityTagHeaderValue(bytes.Value.Etag))
            .ExecuteAsync(ctx);
    }

    /// <summary>
    ///     Serves the scoped-script bundle's source map, which the bundle's last line names (#1073). Only a Debug
    ///     build's emit carries maps, so anywhere else — and for any hash that is not the current bundle — a 404.
    /// </summary>
    internal static Task ServeSourceMapAsync(HttpContext ctx)
    {
        var hash = ctx.Request.RouteValues["hash"] as string;
        if (!ScopedAssetBundle.IsContentHash(hash) || ScopedAssetRegistry.GetSourceMap(hash) is not { } map)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.Bytes(map.Utf8.ToArray(), "application/json; charset=utf-8", entityTag: new EntityTagHeaderValue(map.Etag))
            .ExecuteAsync(ctx);
    }

    /// <summary>
    ///     Serves a baked <c>_rask/a/{hash}.{ext}</c> file from the app's web root when this process's
    ///     registry doesn't carry the hash, with the same headers a registry hit gets.
    /// </summary>
    /// <remarks>
    ///     Read through <see cref="IWebHostEnvironment.WebRootFileProvider" /> rather than a directory, so
    ///     it finds the file wherever the web root is composed from — a published <c>wwwroot</c>, or a
    ///     bundle <c>MapRaskSpa</c> serves from elsewhere. The hash was validated as fixed-length hex
    ///     before it got here, so the path cannot leave <c>_rask/a/</c>.
    /// </remarks>
    private static async Task ServeWebRootAssetAsync(HttpContext ctx, string hash, AssetKind kind)
    {
        var files = ctx.RequestServices.GetService<IWebHostEnvironment>()?.WebRootFileProvider;
        var relative = "_rask/a/" + hash + ScopedAssetBundle.Extension(kind);
        if (files?.GetFileInfo(relative) is not { Exists: true } file)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Response.Headers.Vary = "Accept-Encoding";
        ctx.Response.Headers.ETag = "\"" + hash + "\"";
        ctx.Response.ContentType = ScopedAssetBundle.ContentType(kind);

        // The publish bakes .br/.gz siblings next to each asset; one that matches the negotiated
        // encoding goes out verbatim, with no request-time CPU.
        var encoding = ContentEncodingNegotiation.Negotiate(ctx.Request);
        var suffix = encoding switch
        {
            "br" => ".br",
            "gzip" => ".gz",
            _ => null,
        };

        if (suffix is not null && files.GetFileInfo(relative + suffix) is { Exists: true } sibling)
        {
            ctx.Response.Headers.ContentEncoding = encoding;
            await ctx.Response.SendFileAsync(sibling, ctx.RequestAborted).ConfigureAwait(false);
            return;
        }

        await ctx.Response.SendFileAsync(file, ctx.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    ///     Whether a route template is already on this <see cref="IEndpointRouteBuilder" />.
    /// </summary>
    private static bool IsEndpointMapped(IEndpointRouteBuilder endpoints, string rawTemplate)
    {
        foreach (var source in endpoints.DataSources)
        {
            foreach (var endpoint in source.Endpoints)
            {
                if (endpoint is RouteEndpoint route
                    && string.Equals(route.RoutePattern.RawText, rawTemplate, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // ONE name for the runtime and the hooks' scripts, made from all: the runtime asks for the hooks under its own
    // `?v=`, so that has to move when any of them does, or a browser would keep last release's hooks for a year.
    private static readonly Lazy<string> RuntimeHash = new(
        () => RuntimeScript.HashOf([LoadEmbeddedScript("rask.js"), .. HookBundleTag.Scripts.Select(static script => LoadHooks(script.Name))]));

    private static readonly Lazy<RuntimeScript> Runtime = new(
        () => new RuntimeScript(LoadEmbeddedScript("rask.js"), RuntimeHash.Value));

    private static readonly Lazy<(string Path, RuntimeScript Script)[]> Hooks = new(
        () => [.. HookBundleTag.Scripts.Select(static script => (HooksAt(script.Name), new RuntimeScript(LoadHooks(script.Name), RuntimeHash.Value)))]);

    // Under the app's path base, which is the caller's to add: made once, because every first response asks.
    private static readonly Lazy<string[]> HookUrls = new(
        () => [.. HookBundleTag.Scripts.Select(static script => HooksAt(script.Name) + "?v=" + RuntimeHash.Value)]);

    private static string HooksAt(string script) => HooksPath + (script.Length == 0 ? "" : "/" + script) + ".js";

    private static string LoadHooks(string script) => LoadEmbeddedScript("rask-hooks" + (script.Length == 0 ? "" : "." + script) + ".js");

    private static string LoadEmbeddedScript(string file)
    {
        var asm = typeof(RaskEndpointExtensions).Assembly;
        var name = asm.GetManifestResourceNames()
                       .FirstOrDefault(n => n.EndsWith(".Resources." + file, StringComparison.Ordinal))
                   ?? throw new InvalidOperationException(
                       $"The Rask client script is missing from {asm.GetName().Name} "
                       + $"{asm.GetName().Version}. This is a packaging fault rather than anything in "
                       + $"your app: the assembly should embed {file}. Clear obj/ and bin/ and rebuild; "
                       + "if it persists, the package is damaged — reinstall it, and please report it "
                       + "with the assembly version above.");
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string LoadEmbeddedServiceWorker()
    {
        var asm = typeof(RaskEndpointExtensions).Assembly;
        var name = asm.GetManifestResourceNames()
                       .FirstOrDefault(n => n.EndsWith("rask-sw.js", StringComparison.Ordinal))
                   ?? throw new InvalidOperationException(
                       $"The Rask service worker is missing from {asm.GetName().Name} {asm.GetName().Version}. This is a "
                       + "packaging fault rather than anything in your app: clear obj/ and bin/ and rebuild; if it "
                       + "persists, reinstall the package.");
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void RollbackStaged(SessionUploadStore uploads, List<SessionUploadStore.Entry> staged)
    {
        foreach (var prior in staged)
        {
            uploads.Release(prior.SessionId, prior.Token);
        }
    }

    private static async Task HandleUploadAsync(
        HttpContext ctx,
        string? sessionId,
        LiveSessionStore sessions,
        SessionUploadStore uploads,
        RaskUploadOptions options)
    {
        // The session id is the only credential on this multipart POST (DisableAntiforgery), so
        // guard it like the WS handshake: reject cross-origin posts and require the request's
        // authenticated user to match the session owner.
        if (sessionId is null)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (RefuseSessionRequest(ctx, sessions, sessionId) is { } refusal)
        {
            ctx.Response.StatusCode = refusal;
            return;
        }

        if (!ctx.Request.HasFormContentType)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted).ConfigureAwait(false);
        if (form.Files.Count == 0)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (form.Files.Count > options.MaxFilesPerRequest)
        {
            ctx.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        var staged = new List<SessionUploadStore.Entry>(form.Files.Count);
        foreach (var file in form.Files)
        {
            if (file.Length > options.MaxFileSize)
            {
                RollbackStaged(uploads, staged);
                ctx.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }

            var entry = await StageFileAsync(ctx, uploads, sessionId, file, form, options).ConfigureAwait(false);
            if (entry is null)
            {
                RollbackStaged(uploads, staged);
                ctx.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }

            staged.Add(entry);
        }

        await WriteStagedAsync(ctx, staged).ConfigureAwait(false);
    }

    private static async Task<SessionUploadStore.Entry?> StageFileAsync(
        HttpContext ctx, SessionUploadStore uploads, string sessionId, IFormFile file, IFormCollection form, RaskUploadOptions options)
    {
        long lastModified = 0;
        if (long.TryParse(form[$"{file.Name}__lastModified"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var lm))
        {
            lastModified = lm;
        }

        // StageAsync atomically enforces the cumulative per-session quota: a null return means this
        // file would push the session over MaxBytesPerSession (the temp file is already cleaned up).
        return await uploads.StageAsync(
            sessionId,
            SanitizeUploadFileName(file.FileName),
            string.IsNullOrEmpty(file.ContentType) ? "application/octet-stream" : file.ContentType,
            file.Length,
            DateTimeOffset.FromUnixTimeMilliseconds(lastModified),
            async path =>
            {
                var output = PrivateTempFile.Create(path, asynchronous: true);
                await using (output.ConfigureAwait(false))
                {
                    var input = file.OpenReadStream();
                    await using (input.ConfigureAwait(false))
                    {
                        await input.CopyToAsync(output, ctx.RequestAborted).ConfigureAwait(false);
                    }
                }
            },
            options.MaxBytesPerSession).ConfigureAwait(false);
    }

    private static async Task WriteStagedAsync(HttpContext ctx, List<SessionUploadStore.Entry> staged)
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("files");
            foreach (var entry in staged)
            {
                writer.WriteStartObject();
                writer.WriteString("token", entry.Token);
                writer.WriteString("name", entry.Name);
                writer.WriteNumber("size", entry.Size);
                writer.WriteString("type", entry.ContentType);
                writer.WriteNumber("lastModified", entry.LastModified.ToUnixTimeMilliseconds());
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        await ctx.Response.Body.WriteAsync(ms.ToArray(), ctx.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    ///     Null when an upload or download may act on session <paramref name="sessionId" />; otherwise the
    ///     status to answer it with — 404 for a session that is gone, 403 for a cross-origin request or one
    ///     from anyone but the session's owner.
    /// </summary>
    private static int? RefuseSessionRequest(HttpContext ctx, LiveSessionStore sessions, string sessionId)
    {
        // Peek, not Get: Get cancels the pending removal for good, pinning the session and all it staged.
        if (sessions.Peek(sessionId) is not { } session)
        {
            return StatusCodes.Status404NotFound;
        }

        if (!IsSameOrigin(ctx.Request))
        {
            return StatusCodes.Status403Forbidden;
        }

        try
        {
            return MayDrive(UserOf(ctx), session) ? null : StatusCodes.Status403Forbidden;
        }
        catch (ObjectDisposedException)
        {
            // Only the session's teardown disposes the scope MayDrive reads the owner from: Peek found the
            // session, then its removal — a never-connected page's grace period ending, say — disposed it on
            // another thread. The session is gone, so this is the answer a Peek a moment later would have given,
            // not a 500 (#1207).
            return StatusCodes.Status404NotFound;
        }
    }

    private static async Task HandleDownloadAsync(
        HttpContext ctx,
        string? sessionId,
        string token,
        LiveSessionStore sessions,
        SessionDownloadStore downloads)
    {
        // A leaked download URL must not serve a victim's file to another principal: require the
        // session to still exist and the request to be same-origin and from the session owner
        // before consuming the one-shot entry. A token nobody staged names no session: 404, as a gone one.
        if (sessionId is null)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (RefuseSessionRequest(ctx, sessions, sessionId) is { } refusal)
        {
            ctx.Response.StatusCode = refusal;
            return;
        }

        if (!downloads.TryTake(sessionId, token, out var entry) || entry is null)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        try
        {
            ctx.Response.ContentType = entry.ContentType;
            ctx.Response.Headers.CacheControl = "no-store";
            // The content-type is supplied by whoever staged the download (often echoed from a
            // client upload), so forbid MIME sniffing: paired with the attachment disposition below
            // it keeps a mislabelled file from being sniffed into an inline-rendered HTML/script.
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            // RFC 6266: an ASCII filename= every client reads and filename*= UTF-8 for the rest, so "Jelentés.xlsx" saves as
            // itself — percent-escaping the plain parameter saved it as "Jelent%C3%A9s.xlsx".
            var disposition = new ContentDispositionHeaderValue("attachment");
            disposition.SetHttpFileName(entry.Filename);
            ctx.Response.Headers.ContentDisposition = disposition.ToString();

            if (entry.Bytes is { } bytes)
            {
                ctx.Response.ContentLength = bytes.Length;
                await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted).ConfigureAwait(false);
                return;
            }

            if (entry.TempPath is { } tempPath && File.Exists(tempPath))
            {
                var info = new FileInfo(tempPath);
                ctx.Response.ContentLength = info.Length;
                var fs = File.OpenRead(tempPath);
                await using (fs.ConfigureAwait(false))
                {
                    await fs.CopyToAsync(ctx.Response.Body, ctx.RequestAborted).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            SessionDownloadStore.Release(entry);
        }
    }

    private sealed partial class ServerRuntimeScript : IRaskRuntimeScript
    {
        // Under a path base the tag also carries the prefix, which the runtime reads for its socket URL, the
        // history it pushes and the paths it strips (#1235). An attribute rather than a <base href>: a <base>
        // re-resolves every relative URL in the page — `#section` becomes `/prefix/#section` — and the app may
        // already have one. Omitted without a path base, so that page is byte-for-byte what it was.
        public Component Render() => LiveOptions.PathBase.Length == 0
            ? Script.Src(RuntimePath + "?v=" + Runtime.Value.Hash)
            : Script.Data("rask-base", LiveOptions.PathBase + "/")
                .Src(LiveOptions.PathBase + RuntimePath + "?v=" + Runtime.Value.Hash);
    }

    internal sealed class RaskLiveMarker
    {
        public bool RuntimeMapped;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rask {Version} (Server) starting")]
    private static partial void Starting(ILogger logger, string version);

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "Rask: ShutdownDrainTimeout ({Drain}) is not below HostOptions.ShutdownTimeout ({Shutdown}), so live "
        + "sessions will be aborted at shutdown (the browser sees an abnormal 1006 close and reports a timed-out "
        + "session) instead of closed cleanly. Raise ShutdownTimeout or lower ShutdownDrainTimeout. Note that "
        + "HostOptions.ServicesStopConcurrently is false by default, so other hosted services spend from the same "
        + "budget before Rask's drain is even entered.")]
    private static partial void TightShutdownLadder(ILogger logger, TimeSpan drain, TimeSpan shutdown);
}
