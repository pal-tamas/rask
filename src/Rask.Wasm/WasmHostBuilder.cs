using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Browser;
using Rask.Core.Diagnostics;
using Rask.Core.Diagnostics.DevTools;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Http;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Wasm.Authentication;
using Rask.Wasm.Diagnostics;
using Rask.Wasm.Files;

namespace Rask.Wasm;

/// <summary>
///     An app that runs in the browser alone. The pages are the same components as on a server; what they need from outside comes over
///     HTTP, and the app is published as plain files.
/// </summary>
/// <remarks>
///     <para>
///         <c>rask new Shop --template wasm</c> writes it. There is no database and no account in the browser, so data and sign-in are
///         another server's. When that server is yours, <see href="https://rask.sh/docs/guides/spa/">it can serve the app too</see>.
///     </para>
///     <para>
///         <c>dotnet publish -c Release</c> writes the files. Put them on any static host, and have it serve <c>index.html</c> for an address
///         it has no file for. Under a folder, as on GitHub Pages, publish with <c>-p:RaskPathBase=/shop</c>. <see href="https://rask.sh/docs/guides/prerendering/">Pages written at publish</see> are there to read
///         before the app has loaded.
///     </para>
///     <para><b>Faster code, a larger download</b></para>
///     <para>
///         <c>dotnet publish -c Release -p:RaskWasmAot=true</c> compiles the app to WebAssembly ahead of time. It takes the workload
///         <c>wasm-tools</c> and several minutes. Then a type of your own in a form is registered once as the app starts, with
///         <c>RaskBinding.RegisterParsable&lt;Sku&gt;()</c>, and a type you read as JSON is named in a <c>JsonSerializerContext</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A key or a password in <c>wwwroot/appsettings.json</c>. The whole app is sent to the reader, its settings too: what is secret
///         stays on a server.
///     </para>
/// </remarks>
/// <example>
///     <code lang="cs">
/// // Program.cs
/// var host = WasmHostBuilder.CreateDefault();
/// await host.Run&lt;App&gt;();
///     </code>
/// </example>
/// <page address="wasm" description="Write a web app in C# that runs in the browser alone, on WebAssembly: setup, data over HTTP, publishing to a static host, ahead-of-time compilation." title="An app in the browser" group="Browser &amp; devices" order="2" steps="none" search="A web app in C# on WebAssembly, no server" />
public sealed class WasmHostBuilder
{
    private WasmHostBuilder()
    {
        Services = new ServiceCollection();
        Services.AddLogging();

        // Each event gets the app's scoped services fresh, as a server session's does.
        EventScopeCatalog.Add(Services);
        Services.AddSingleton<RouteState>();
        // Who reads the page: in the browser, the browser's own zone (the clock's local one) and no address.
        Services.AddSingleton(static sp => new Reader(sp.GetService<TimeProvider>()));
        // The declared state bag. Singleton here for the same reason RouteState is: the whole WASM app is a
        // single session. It works exactly as it does on the server — what differs is that nothing carries
        // it anywhere, because a WASM app has no server-side session to rebuild. Registered so a component
        // shared between the two hosts resolves on both instead of failing DI only on this one.
        Services.AddSingleton<PersistentState>();
        Services.AddSingleton<IPersistentState>(sp => sp.GetRequiredService<PersistentState>());
        Services.AddSingleton<IBrowserFileBackend, WasmFileBackend>();
        Services.AddSingleton<IDownloadSink, WasmDownloadSink>();
        Services.AddSingleton<Navigator>();
        Services.AddSingleton<PageVisibility>();
        Services.AddSingleton<IPageResponse, WasmPageResponse>();
        // Transient user messages / toasts (a flash-message pattern). Singleton = one queue for the app instance
        // (the whole WASM app is a single session), so a message queued before a NavigateTo survives it.
        Services.AddSingleton<IToaster, Toaster>();

        // Singleton, unlike the server's scoped registration: the whole WASM app is one visitor, so
        // there is exactly one culture for its lifetime.
        // The options are a factory, registered before AddRaskCulture so its own TryAdd of them is a no-op:
        // AddRaskCulture runs its callback at once, and this constructor runs before Program.cs calls
        // UseCulture — a callback handed to it here configured nothing.
        // Before AddRaskCulture, whose remember-nothing fallback is a TryAdd.
        Services.TryAddSingleton<IRaskCulturePersistence, WasmCulturePersistence>();
        Services.AddSingleton(_ => CultureOptions());
        Services.AddRaskCulture(configure: null, ServiceLifetime.Singleton);
        // Typed browser API wrappers, Singleton (one per app instance). Registered via the shared helper
        // (RaskBrowserApis) so the interface → impl list lives in one place for both hosts. TryAdd inside it
        // means an app can pre-register a better implementation and win. What only WebAssembly can run is
        // Rask.Web's, generated into this assembly as extension members — nothing to register.
        Services.AddCoreBrowserApis(ServiceLifetime.Singleton);
        AddUserServices();
        Services.AddAuthorizationCore();
        // IJSRuntime backed by the WASM JSImport/JSExport bridge. Singleton — one
        // runtime per app instance. JSInterop.Init(...) binds it to the bridge.
        Services.AddSingleton<WasmJSRuntime>();
        Services.AddSingleton<IJSRuntime>(sp => sp.GetRequiredService<WasmJSRuntime>());
    }

    // Who the tab is for, the sign-in it can end, and the client it reaches its own server with.
    private void AddUserServices()
    {
        Services.TryAddSingleton<IUserProvider, AnonymousUserProvider>();
        // WasmAuthSignIn posts sign-out to the server, so it needs an HttpClient. Registering the sign-in
        // service without one made IAuthSignIn — a contract Rask.Core promises on every host — resolvable on
        // Server but a DI failure here, at the injection site, in any app that hadn't happened to
        // register an HttpClient of its own. TryAdd, so an app that registers one (typed clients, a handler
        // chain, a different base address) still wins.
        //
        // The factory is lazy on purpose: BaseAddress reads the page origin back through the JS module, which
        // only answers after Run has imported it. Resolving before then (or off-browser, in a test)
        // yields a relative "/" — not a legal HttpClient.BaseAddress — so leave it unset in that case rather
        // than throwing out of a service factory.
        //
        // A 401 from the page's own origin makes a tab that had a user ask who the browser carries now
        // (SignInRefusals, WasmUserWatch): Rask's own API refusing the tab is how a sign-in that ended elsewhere shows.
        // Each request to that origin carries the page proof an inside API asks for (OwnPageProof).
        Services.TryAddSingleton(sp =>
            Uri.TryCreate(BaseAddress, UriKind.Absolute, out var origin)
                ? new HttpClient(new SignInRefusals(sp, origin) { InnerHandler = new OwnPageProof(origin) { InnerHandler = new HttpClientHandler() } })
                {
                    BaseAddress = origin
                }
                : new HttpClient());
        Services.TryAddSingleton<WasmUserWatch>();
        Services.TryAddSingleton<IAuthSignIn, WasmAuthSignIn>();
    }

    private WebAppManifest? _manifest;
    private Action<RaskCultureOptions>? _configureCulture;
    private System.Reflection.Assembly? _app;
    private bool _zoneNamed;

    // The wire-payload shape this app renders with, snapshotted from RaskLiveOptions in CreateDefault
    // and handed to the WasmLiveSession — a per-session value instead of the former process-global
    // LiveOptions.DiffMode static. WASM is single-threaded so it never raced, but carrying it on the
    // session keeps both hosts on one uniform mechanism.
    private LiveDiffMode _diffMode = LiveDiffMode.Auto;

    /// <summary>The DI container for the app. Register your services here before calling <see cref="Run{TApp}" />.</summary>
    public IServiceCollection Services { get; }

    /// <summary>
    ///     Makes the app an installable PWA from a typed <see cref="WebAppManifest" /> — the framework
    ///     injects the <c>&lt;link rel="manifest"&gt;</c> (a <c>data:</c> URL with sub-path-correct absolute
    ///     URLs) and <c>&lt;meta name="theme-color"&gt;</c> at boot, so there's no <c>manifest.webmanifest</c>
    ///     to hand-write. The WASM counterpart to the Server host's <c>AddRaskPwa</c>. Call before
    ///     <see cref="Run{TApp}" />:
    ///     <code>
    ///     host.UsePwa(new WebAppManifest { Name = "My App", ThemeColor = "#512BD4",
    ///         Icons = [new ManifestIcon("icon.svg", "any", "image/svg+xml", "any maskable")] });
    ///     </code>
    /// </summary>
    public WasmHostBuilder UsePwa(WebAppManifest manifest)
    {
        _manifest = manifest;
        return this;
    }

    /// <summary>
    ///     The languages this app ships, and how a visitor's is chosen — on top of what <c>Rask:Cultures</c>
    ///     in <c>wwwroot/appsettings.json</c> names (the host's <c>appsettings.json</c> for a hosted client).
    /// </summary>
    /// <remarks>
    ///     With neither, culture support stays off and the app renders exactly as it did before:
    ///     <c>&lt;html lang="en"&gt;</c> with no <c>dir</c>.
    ///     <para>
    ///         <b>A WASM app needs ICU to format another language</b>, roughly a megabyte. The build ships it
    ///         when <c>Rask:Cultures</c> names a language that is not English; a language added only here needs
    ///         <c>&lt;RaskGlobalization&gt;true&lt;/RaskGlobalization&gt;</c> in the project file. Without it every
    ///         culture formats identically — the app still runs, and says so once at startup.
    ///     </para>
    ///     <code>
    ///     host.UseCulture(c => c.DefaultCulture = Culture.Hu);
    ///     </code>
    /// </remarks>
    public WasmHostBuilder UseCulture(Action<RaskCultureOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _configureCulture += configure;
        return this;
    }

    /// <summary>
    ///     The zone of the clock on the app's wall, as an IANA id — what <c>AddRask(timeZone: …)</c> is on a server:
    ///     <c>host.UseTimeZone("Europe/Budapest")</c>. Without it, <c>"TimeZone"</c> in the app's settings file names it
    ///     (<c>wwwroot/appsettings.json</c>, baked by the build), else the app's home region keeps it
    ///     (<see cref="RaskCulture.HomeRegion" />: <c>"Cultures": [ "hu" ]</c> is Europe/Budapest) — never the browser's. A
    ///     home region of several zones (<c>en</c> is US) with none named fails the build.
    /// </summary>
    /// <param name="timeZone">An IANA zone id, such as <c>"Europe/Budapest"</c>.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <see cref="Clock.Today" /> and a moment's <c>Day</c> read it, and <c>Format.Day</c>/<c>Format.Moment</c> show a
    ///     UTC moment on it — so a visitor abroad sees the times the app's own users see.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="timeZone" /> names no zone the runtime knows.</exception>
    public WasmHostBuilder UseTimeZone(string timeZone)
    {
        AmbientClock.Configure(timeZone, $"UseTimeZone(\"{timeZone}\")");
        _zoneNamed = true;
        return this;
    }

    // Rask:Cultures as the build baked it, then what Program.cs said — code has the last word, as on the server.
    private RaskCultureOptions CultureOptions()
    {
        var options = new RaskCultureOptions();
        ConfiguredCultures.AddTo(options, _app);
        _configureCulture?.Invoke(options);
        return options;
    }

    /// <summary>
    ///     Page origin (e.g. "https://localhost:5050/") suitable for use as <see cref="HttpClient.BaseAddress" />.
    ///     Read this lazily inside an <see cref="IServiceCollection" /> factory so the call happens after
    ///     <see cref="Run{TApp}" /> has imported the JS module.
    /// </summary>
    public static string BaseAddress => JSInterop.GetBaseAddress();

    /// <summary>Creates a builder with framework-default live options (<see cref="LiveDiffMode.Auto" />).</summary>
    public static WasmHostBuilder CreateDefault() => CreateDefault(null);

    /// <summary>
    ///     WASM-side bootstrap. Defaults to <see cref="LiveDiffMode.Auto" /> — the
    ///     diff codec is end-to-end validated on both the <c>Rask.Server</c> live
    ///     runtime (164/164 Playwright tests) and the WASM runtime (266/266
    ///     Playwright tests + 107 standalone WASM tests). Override with:
    ///     <code>
    ///         WasmHostBuilder.CreateDefault(o => o.DiffMode = LiveDiffMode.DisabledFull)
    ///     </code>
    ///     to restore the pre-codec ship-full-HTML behaviour.
    /// </summary>
    public static WasmHostBuilder CreateDefault(Action<RaskLiveOptions>? configureLive)
    {
        var builder = new WasmHostBuilder();
        if (configureLive is not null)
        {
            var opts = new RaskLiveOptions();
            configureLive(opts);
            builder._diffMode = opts.DiffMode;
            // Only propagate a non-empty user-supplied PathBase; an explicit
            // override should win over the auto-detect that Run performs
            // later. An empty value here means "I didn't set one — auto-detect
            // from <base href> at boot."
            if (opts.PathBase.Length > 0)
            {
                LiveOptions.PathBase = opts.PathBase;
            }
        }
        // No configure → the session renders in the framework default (LiveDiffMode.Auto).

        return builder;
    }

    /// <summary>
    ///     Boots the app: imports the JS bridge, auto-detects the path base from <c>&lt;base href&gt;</c>,
    ///     builds the service provider, instantiates <typeparamref name="TApp" /> (wrapped in a root error
    ///     boundary), and performs the first render. Returns once the initial render has been applied.
    /// </summary>
    /// <typeparam name="TApp">
    ///     The root <see cref="Component" /> for the app. It renders into <c>&lt;body&gt;</c>; Rask composes
    ///     the document around it (RASK021 flags a root that builds the shell itself).
    /// </typeparam>
    public async Task Run<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>()
        where TApp : Component
    {
        // Whose assembly the build baked Rask:Cultures into.
        _app ??= typeof(TApp).Assembly;

        // The head every page starts with — the kit's dark-mode script and stylesheets — so App.cs is a title and a router.
        // Registered before either path below builds the container, so the boot and the baked pages agree.
        Services.TryAddSingleton(RaskDocument.For(typeof(TApp).Assembly, WasmHostBuilderExtensions.UiEnabled(this), WasmHostBuilderExtensions.Toasts(this)));

        // Publish-time prerendering, driven from the app's OWN entry point. Program.cs is where the
        // services are registered, so a generated entry point compiled without it would leave every
        // page that injects anything with nothing to inject. Reusing the real one costs the author
        // nothing to learn and keeps the registrations in one place.
        //
        // Asked for by environment variable rather than inferred from a non-browser target framework:
        // this assembly also builds for net11.0 for its own tests, and those call Run expecting a
        // boot.
        if (WasmPrerender.RequestedOutput is { Length: > 0 } prerenderOutput)
        {
            // The batteries, exactly as BootAsync applies them. This path returns before BootAsync, so
            // without this the prerender renders against a container that never got them: a page
            // injecting anything a battery registers throws, RootErrorBoundary catches it, every route
            // fails to prerender, for a reason the page cannot name. No test can
            // see it — the two halves live in different assemblies and compose only here.
            RaskWasmBatteryRegistry.Apply(this, Services);

            await WasmPrerender
                .RunAsync<TApp>(BuildServices(), prerenderOutput, TimeSpan.FromSeconds(30), _manifest, RunningOfItsOwn())
                .ConfigureAwait(false);
            return;
        }

        try
        {
            await BootAsync<TApp>().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Everything below runs before there is a mounted tree, so RootErrorBoundary — which needs
            // one to render its fallback into — cannot cover any of it. Without this, a throw here
            // escapes through runMain() as an opaque rejected promise and the visitor is left on the
            // splash spinner for ever, which is indistinguishable from a slow network (#817).
            //
            // Reported from here rather than from JS because only this side has the exception; to JS
            // it is a rejection with nothing useful attached.
            ReportBootFailure(ex);
            throw;
        }
    }

    // The first hosted service that is the app's and not the framework's: what it does, it does on every page.
    private Type? RunningOfItsOwn()
    {
        foreach (var service in Services)
        {
            if (service.IsKeyedService || service.ServiceType != typeof(Microsoft.Extensions.Hosting.IHostedService))
            {
                continue;
            }

            var type = service.ImplementationType ?? service.ImplementationInstance?.GetType() ?? service.ImplementationFactory?.Method.ReturnType ?? service.ServiceType;
            if (type.Assembly.Equals(_app) || !(type.Assembly.GetName().Name ?? string.Empty).StartsWith("Rask.", StringComparison.Ordinal))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>Builds the app's container. Boot and the prerender pass both come through here, so they agree on it.</summary>
    /// <remarks>
    ///     Adds the browser console logger first when the app registered no logging provider. The framework's
    ///     diagnostics are forwarded into this container's logger factory, and without a provider every one of them
    ///     was written nowhere (#1096).
    /// </remarks>
    internal ServiceProvider BuildServices()
    {
        BrowserConsoleLoggerProvider.AddIfNoneRegistered(Services);

        // The app's own classes its pages and components ask for (AppServiceRegistry), after everything Program.cs said:
        // TryAdd, so one it registered itself wins. The app's module initializer writes the list, so it runs first.
        if (_app is { } app)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(app.ManifestModule.ModuleHandle);
        }

        AppServiceRegistry.AddTo(Services);
        var provider = Services.BuildServiceProvider();

        // The app's language, which its text is ordered in (RaskCulture.App); the visitor's is pinned as the process's
        // default culture by WasmCultureSeeder, and in a one-language app they are the same.
        RaskCulture.UseApp(provider.GetService<RaskCultureOptions>());
        UseAppZone(provider.GetService<RaskCultureOptions>());

        // A language the app supports but carries no CLDR data for fails here, as a server's start does, rather than
        // write its country and currency names as bare codes.
        if (provider.GetService<RaskCultureOptions>() is { } supported)
        {
            CldrData.RefuseUncarried(supported);
        }

        // The render path looks for a culture only once some host has named one. The options exist only
        // now, so this is the first point it can be told — before the first render either path makes.
        if (provider.GetService<RaskCultureOptions>() is { SupportedCultures.Count: > 0 } cultures)
        {
            RaskCulture.IsEnabled = true;

            // The languages the app writes into its URLs, on the one route the whole app shares — so the router,
            // every generated link and the prerender pass read the same list.
            if (UrlLanguages.Enable(cultures) is { } languages)
            {
                provider.GetRequiredService<RouteState>().Languages = languages;
            }
        }

        return provider;
    }

    // The app's wall clock: UseTimeZone's, else Rask:TimeZone as the build baked it, else the one zone of the app's home
    // region (the first of Rask:Cultures) — never the browser's. A region of several zones fails the build before it gets
    // here; named only in code (UseCulture) it fails here, as a server's start does.
    private void UseAppZone(RaskCultureOptions? cultures)
    {
        if (_zoneNamed)
        {
            AmbientClock.HomeZone = null;
            return;
        }

        if (ConfiguredZoneOf(_app) is { } baked)
        {
            AmbientClock.Configure(baked, $"Rask:TimeZone \"{baked}\"");
            AmbientClock.HomeZone = null;
            return;
        }

        HomeRegions.UseZoneOf(cultures is { SupportedCultures.Count: > 0 } or { DefaultCulture: not null }
            ? ((IAppLanguageSource)cultures).AppLanguage
            : null);
    }

    // Rask:TimeZone as the build read it out of the app's settings file ([assembly: AssemblyMetadata("Rask.TimeZone", …)]).
    private static string? ConfiguredZoneOf(System.Reflection.Assembly? app) =>
        app?.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), inherit: false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(static a => string.Equals(a.Key, "Rask.TimeZone", StringComparison.Ordinal))?.Value is { Length: > 0 } zone
            ? zone
            : null;

    /// <summary>The boot sequence proper. See <see cref="Run{TApp}" />, which reports its failures.</summary>
    private async Task
        BootAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>()
        where TApp : Component
    {
        await ImportRuntimeAsync().ConfigureAwait(false);

        // The batteries, at the last moment services can still be added — after everything Program.cs did,
        // including any Configure block that turned one off. Inert unless the app references the `Rask`
        // package, which is what registers the wiring.
        RaskWasmBatteryRegistry.Apply(this, Services);

        // The in-page devtools, when this is a Debug build that carries Rask.DevTools — at the same last
        // moment, for the same reason. Found by name, so the app writes nothing.
        RaskDevToolsLoader.TryAttach(Services);

        var provider = BuildServices();

        // Route framework diagnostics into the app's own logging before anything can report one. Until
        // this existed, WASM was the one host where a swallowed framework fault never reached the app's
        // configured providers at all — it went to the seam's stderr default and nowhere else.
        RaskWasmDiagnostics.Install(provider.GetService<ILoggerFactory>());

        // Bind the singleton JSRuntime into the static [JSImport]/[JSExport] bridge
        // BEFORE any user code can resolve IJSRuntime and start dispatching.
        JSInterop.Init(provider.GetRequiredService<WasmJSRuntime>());

        var root = CreateRoot<TApp>(provider);

        var routeState = provider.GetRequiredService<RouteState>();
        RouteSeeder.Seed(JSInterop.GetLocation(), routeState);
        Console.WriteLine($"[Rask.Wasm] initial path={routeState.Path}");

        var arrival = SettleCulture(provider, routeState);

        // The app's own resources in the reader's language, before anything looks one up (WasmSatellites).
        await WasmSatellites.LoadReaders(provider).ConfigureAwait(false);

        await LoadUserAsync(provider).ConfigureAwait(false);

        var session = new WasmLiveSession(
            root,
            provider,
            _diffMode,
            WasmHostBuilderExtensions.HandlerBudget(this));
        JSInterop.Init(session);

        // The session registers itself with the hot-reload coordinator in the base ctor and is
        // repainted from there; this only adds the "applied" indicator. No-op unless the runtime
        // supports metadata updates, which a trimmed (published) bundle does not.
        HotReload.WasmHotReloadBridge.Subscribe();

        // InitialRenderAsync builds and pushes the first frame to JS itself (zero-copy applyRender), and
        // the returned bytes are just for the diagnostic below.
        var payload = await session.InitialRenderAsync(arrival).ConfigureAwait(false);
        Console.WriteLine($"[Rask.Wasm] first render payload bytes={payload.Length}");
        Console.WriteLine("[Rask.Wasm] first render applied");

        await ApplyManifestAsync(provider).ConfigureAwait(false);

        // The app's other languages, after the first paint: in place before the reader can switch to one.
        await WasmSatellites.LoadOthers(provider).ConfigureAwait(false);

        await StartHostedServicesAsync(provider).ConfigureAwait(false);
    }

    // The visitor's language, settled before the first render for the same reason the route is: painting in the
    // wrong one and correcting it afterwards is a flash the visitor sees. Under URL languages the address decides
    // it — now and on every navigation after — and a first visit to the bare root may be sent on to its language's
    // root, whose address is returned for the first frame to put in the browser's.
    private static string? SettleCulture(IServiceProvider provider, RouteState routeState)
    {
        var arrival = WasmCultureSeeder.Seed(provider);
        if (provider.GetService<IRaskCulture>() is { } culture)
        {
            UrlCulture.Follow(routeState, culture);
        }

        return arrival;
    }

    // Registered IHostedServices — the browser analogue of the generic host starting them, so an
    // AddHostedService line means the same thing on both hosts instead of silently doing nothing here.
    //
    // LAST in the boot sequence, deliberately, for two reasons. A background service is free to mutate
    // state and call StateHasChanged, and until InitialRenderAsync has run there is no mounted tree to
    // render into. And a plain IHostedService (not a BackgroundService) does its work *inside*
    // StartAsync, so starting these any earlier would let a slow one delay the manifest injection — or,
    // if it never returns, hold up everything after `await Run<App>()` in the user's Program.cs
    // with no clue as to why. Nothing after this point can be starved.
    private static async Task StartHostedServicesAsync(IServiceProvider provider)
    {
        var hostedServices = new WasmHostedServices(provider);
        JSInterop.Init(hostedServices);
        await hostedServices.StartAsync().ConfigureAwait(false);
    }

    private static async Task ImportRuntimeAsync()
    {
        Console.WriteLine($"[Rask.Wasm] Rask {RaskVersion.Current} (WASM) starting");
        Console.WriteLine("[Rask.Wasm] importing rask.wasm.js …");
        await JSInterop.ImportJsModuleAsync().ConfigureAwait(false);
        Console.WriteLine("[Rask.Wasm] rask.wasm.js imported");

        // Auto-detect the app's sub-path from <base href> so head-emitted asset
        // URLs (e.g. /Rask/_rask/a/{hash}.css for a GH Pages deploy at /Rask/)
        // resolve correctly. Skipped if the user already configured PathBase
        // explicitly in CreateDefault(o => o.PathBase = ...) — the static
        // accessor is non-empty in that case.
        if (LiveOptions.PathBase.Length == 0)
        {
            LiveOptions.PathBase = RaskPath.Normalize(JSInterop.GetBasePath());
            Console.WriteLine($"[Rask.Wasm] auto-detected PathBase='{LiveOptions.PathBase}'");
        }
    }

    private static RootErrorBoundary CreateRoot<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
        IServiceProvider provider)
        where TApp : Component
    {
        var app = ActivatorUtilities.CreateInstance<TApp>(provider);
        // Wrap the App in an implicit RootErrorBoundary so an uncaught render / lifecycle /
        // event-handler exception anywhere in the user's tree renders a styled fallback
        // page instead of leaving the browser on a blank screen.
        // A chain carries properties and DI services; `app` is neither, and this is the root, so there is
        // no parent render context whose GetOrCreate a chain would route through. RASK014's reason to
        // exist is absent here.
#pragma warning disable RASK014
        return new RootErrorBoundary(app) { Defaults = provider.GetService<RaskDocumentDefaults>() };
#pragma warning restore RASK014
    }

    private static async Task LoadUserAsync(IServiceProvider provider)
    {
        if (provider.GetService<IUserProvider>() is not { } userProvider)
        {
            return;
        }

        try { await userProvider.EnsureLoaded().ConfigureAwait(false); }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error,
                "Rask.Wasm",
                "[Rask.Wasm] IUserProvider.EnsureLoaded failed",
                ex);
        }
    }

    // Inject the typed web app manifest (if configured) — a data: URL <link rel="manifest"> with
    // sub-path-correct absolute URLs, plus <meta name="theme-color">. Non-fatal on failure.
    private async Task ApplyManifestAsync(IServiceProvider provider)
    {
        if (_manifest is null)
        {
            return;
        }

        try
        {
            await provider.GetRequiredService<IJSRuntime>()
                .InvokeVoidAsync("__raskPwa.applyManifest", _manifest.ToJson())
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Warning, "Rask.Wasm", "[Rask.Wasm] applying web app manifest failed", ex);
        }
    }

    /// <summary>
    ///     Puts a boot failure on the page and into the app's own logging, best-effort on both counts.
    /// </summary>
    /// <remarks>
    ///     Never throws. It runs from a catch block on the way to rethrowing the original exception, and
    ///     losing that one to a secondary failure in the reporter would be strictly worse than reporting
    ///     nothing: the console still has the rethrow. The JS call in particular is expected to fail when
    ///     the boot got no further than importing the module.
    /// </remarks>
    internal static void ReportBootFailure(Exception ex)
    {
        try
        {
            RaskDiagnostics.Report(RaskLogLevel.Error, "Rask.Wasm", "[Rask.Wasm] the app failed to start", ex);
        }
        catch
        {
            // Diagnostics are installed partway through boot; before that there is nothing to report to.
        }

        try
        {
            JSInterop.BootFailed("The app failed to start.", ex.ToString());
        }
        catch
        {
            // No JS module yet (the import is the first thing boot does, and it can be what failed).
        }
    }
}
