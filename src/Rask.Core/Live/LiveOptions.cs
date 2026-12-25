namespace Rask.Core.Live;

/// <summary>
///     Static accessor for the live options that back the content-addressed asset registries and the URLs a page
///     writes. A server host keeps its own (<c>MapRask&lt;TApp&gt;()</c> names them from its <see cref="RaskLiveOptions" />),
///     read through the services of the work in progress, so two hosts in one process each write their own URLs and build
///     their own bundle; outside any host's work — and in a host that never names one: a WASM app, a standalone bootstrap,
///     a prerender — a read is the process's value, which the setters write. The per-render <c>DiffMode</c> is carried on
///     each <c>LiveSession</c> (see <see cref="LiveSessionBase" />).
/// </summary>
public static class LiveOptions
{
    // The process's own values: a WASM app's, a standalone host's, a prerender's. A server host keeps its own
    // (HostLiveOptions), so two hosts side by side never write each other's URLs or build each other's bundle; a test
    // keeps its flow's (Use…). Outside any host's work and any such flow, a read is the process's.
    private static string _pathBase = string.Empty;
    private static bool? _minify;
    private static bool? _isDevelopment;

    private static readonly FlowOverride<string> FlowPathBase = new();
    private static readonly FlowOverride<bool?> FlowMinify = new();
    private static readonly FlowOverride<bool?> FlowDevelopment = new();

    // Whether a host has named a value of its own while another was the process's (sticky): until one has, a read is
    // the one field read it always was.
    private static int _hostsNamed;
    private static int _hostsVary;

    /// <summary>
    ///     Resolved scoped-CSS minification switch read by <see cref="ScopedAssets.ScopedAssetRegistry" />
    ///     when it builds the bundle. <c>null</c> (default) = unresolved/off — <c>MapRask</c> resolves the
    ///     auto default from <see cref="RaskLiveOptions.MinifyScopedAssets" /> + the host environment; a
    ///     standalone host (or a test) can also set it directly.
    /// </summary>
    /// <remarks>
    ///     The host's whose work is in progress, once a host has resolved its own (<c>MapRask</c>) — the bundle is built,
    ///     and cached, per value — else the process's, which this setter writes.
    /// </remarks>
    public static bool? MinifyScopedAssets
    {
        get
        {
            if (FlowMinify.TryGet(out var flow))
            {
                return flow;
            }

            return Volatile.Read(ref _hostsVary) == 0 ? _minify : Host()?.MinifyScopedAssets ?? _minify;
        }

        set
        {
            _minify = value;
            if (Volatile.Read(ref _hostsNamed) != 0)
            {
                HostsVary();
            }
        }
    }

    /// <summary>
    ///     Whether the app is running in Development, for a host that cannot say so itself — a browser (WASM) app
    ///     sets it at startup. <c>null</c> (default) = unresolved, in which case the error page falls back to
    ///     reading the standard ASP.NET environment variables itself.
    /// </summary>
    /// <remarks>
    ///     This decides whether an error page shows the exception — type, message, stack, source — or only
    ///     a reference to the log line that holds it, so getting it wrong is expensive in exactly the moment
    ///     it matters. Unresolved and with neither variable saying Development, it is NOT Development. Core cannot ask
    ///     the host directly — it takes no dependency on <c>Microsoft.Extensions.Hosting</c>, deliberately
    ///     — and the environment-variable fallback it used instead is only correct when the environment
    ///     arrived that way. <c>dotnet run --environment Development</c>, <c>appsettings.json</c>,
    ///     assigning <c>builder.Environment.EnvironmentName</c>, and IDE profiles that set configuration
    ///     rather than the process environment all select Development without setting a variable, and all
    ///     of them silently produced the production error page while developing (#605). A server host
    ///     therefore answers for itself, from its <c>IHostEnvironment</c>, in its own services (<c>AddRask</c>
    ///     registers it) — and that answer wins over this one, which no host writes: a process-wide value set by
    ///     the first host to start once decided whether every later host's visitors were shown exception text.
    ///     This is the last word only where no host answered: a WASM app, a component rendered outside a host.
    /// </remarks>
    public static bool? IsDevelopment
    {
        get => FlowDevelopment.TryGet(out var flow) ? flow : _isDevelopment;
        set => _isDevelopment = value;
    }

    /// <summary>
    ///     The <see cref="AppContext" /> data name <see cref="PathBase" /> is also published under, for a package that
    ///     must know the deploy's path base without referencing <c>Rask.Core</c>.
    /// </summary>
    /// <remarks>
    ///     Rask.Storage is the reader: Core travels only inside the hosts that render components, so a battery that
    ///     named this class could not start on the SPA or meta lanes (#1086). Keep the string in step with its copy
    ///     there, which a Storage test pins.
    /// </remarks>
    internal const string PathBaseDataName = "Rask.PathBase";

    /// <summary>
    ///     The <see cref="AppContext" /> data name a <see cref="Func{TResult}" /> answering <see cref="PathBase" /> for the
    ///     work in progress is published under, once a host keeps a path base of its own — what Rask.Storage reads first.
    /// </summary>
    internal const string PathBaseReaderDataName = "Rask.PathBase.Reader";

    /// <summary>
    ///     Active URL prefix (see <see cref="RaskLiveOptions.PathBase" />).
    ///     Always normalized: <c>""</c> or <c>"/segment"</c> (no trailing slash).
    /// </summary>
    /// <remarks>
    ///     The path base of the host whose work is in progress — a server host keeps its own, so two hosts in one
    ///     process each write their own URLs — else the process's, which this setter writes: a WASM app's, a standalone
    ///     host's, a prerender's.
    /// </remarks>
    public static string PathBase
    {
        get
        {
            if (FlowPathBase.TryGet(out var flow))
            {
                return flow;
            }

            return Volatile.Read(ref _hostsVary) == 0 ? _pathBase : Host()?.PathBase ?? _pathBase;
        }

        set
        {
            _pathBase = RaskPath.Normalize(value);
            AppContext.SetData(PathBaseDataName, _pathBase);
            if (Volatile.Read(ref _hostsNamed) != 0)
            {
                HostsVary();
            }
        }
    }

    /// <summary>
    ///     Makes <paramref name="pathBase" /> — and <paramref name="minify" />, when it is set — the values of the host whose
    ///     services are <paramref name="services" />.
    /// </summary>
    /// <remarks>
    ///     A host that registered no <see cref="HostLiveOptions" /> — a hand-wired one — has none of its own, and sets the
    ///     process's, as every host did before.
    /// </remarks>
    internal static void UseForHost(IServiceProvider services, string pathBase, bool? minify = null)
    {
        var normalized = RaskPath.Normalize(pathBase);
        if (services.GetService(typeof(HostLiveOptions)) is not HostLiveOptions host)
        {
            PathBase = normalized;
            if (minify is not null)
            {
                MinifyScopedAssets = minify;
            }

            return;
        }

        host.PathBase = normalized;
        host.MinifyScopedAssets = minify ?? host.MinifyScopedAssets;
        Volatile.Write(ref _hostsNamed, 1);
        if (!string.Equals(normalized, _pathBase, StringComparison.Ordinal) || host.MinifyScopedAssets != _minify)
        {
            HostsVary();
        }
    }

    /// <summary>
    ///     Makes <paramref name="minify" /> the <see cref="MinifyScopedAssets" /> of the host whose services are
    ///     <paramref name="services" /> unless it has one already — its environment's default; the process's, for a host
    ///     with no <see cref="HostLiveOptions" />, unless that has one.
    /// </summary>
    internal static void DefaultMinifyForHost(IServiceProvider services, bool minify)
    {
        if (services.GetService(typeof(HostLiveOptions)) is not HostLiveOptions host)
        {
            _minify ??= minify;
            return;
        }

        if (host.MinifyScopedAssets is null)
        {
            host.MinifyScopedAssets = minify;
            Volatile.Write(ref _hostsNamed, 1);
            if (minify != _minify)
            {
                HostsVary();
            }
        }
    }

    /// <summary>
    ///     Makes <paramref name="pathBase" /> the path base of the calling flow — the test that calls it and what it
    ///     awaits — until the scope is disposed. Test seam: the process's is every other test's too.
    /// </summary>
    internal static IDisposable Use(string pathBase)
    {
        var scope = FlowPathBase.Use(RaskPath.Normalize(pathBase));
        PublishReader();
        return scope;
    }

    /// <summary>Makes <paramref name="minify" /> the calling flow's <see cref="MinifyScopedAssets" /> until disposed. Test seam.</summary>
    internal static IDisposable UseMinify(bool? minify) => FlowMinify.Use(minify);

    /// <summary>Makes <paramref name="isDevelopment" /> the calling flow's <see cref="IsDevelopment" /> until disposed. Test seam.</summary>
    internal static IDisposable UseDevelopment(bool? isDevelopment) => FlowDevelopment.Use(isDevelopment);

    /// <summary>
    ///     The path base of the host whose services are <paramref name="services" /> — for host code that holds them where
    ///     no work of its own is ambient (a socket's loop) — else what <see cref="PathBase" /> reads.
    /// </summary>
    internal static string PathBaseOf(IServiceProvider? services) =>
        FlowPathBase.TryGet(out var flow)
            ? flow
            : (services?.GetService(typeof(HostLiveOptions)) as HostLiveOptions)?.PathBase ?? PathBase;

    private static HostLiveOptions? Host() => Ambient.Services?.GetService(typeof(HostLiveOptions)) as HostLiveOptions;

    private static void HostsVary()
    {
        if (Interlocked.Exchange(ref _hostsVary, 1) == 0)
        {
            PublishReader();
        }
    }

    private static void PublishReader() => AppContext.SetData(PathBaseReaderDataName, (Func<string>)(static () => PathBase));
}
