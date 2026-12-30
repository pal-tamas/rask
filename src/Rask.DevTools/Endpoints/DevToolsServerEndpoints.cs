using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Core.Diagnostics.DevTools;
using Rask.DevTools.Probe;
using Rask.Server;
using Rask.Server.Authentication;
using Rask.Server.DevTools;

namespace Rask.DevTools.Endpoints;

/// <summary>
///     The devtools on a Server host: the host script, the tag a page loads it with, and who may open the panel.
/// </summary>
internal sealed class DevToolsServerEndpoints : IRaskServerDevTools
{
    /// <summary>Everything the devtools serve lives under this prefix, their own panel pages included.</summary>
    internal const string Prefix = DevToolsProbe.PanelPrefix;

    /// <summary>Where the host script is served, under the app's path base.</summary>
    internal const string HostScriptPath = Prefix + "/host.js";

    // The panel page itself, at the prefix's own root.
#pragma warning disable S1075 // a URL's trailing slash, not a file-system path delimiter
    private const string PanelPath = Prefix + "/";
#pragma warning restore S1075

    /// <summary>Where the panel page's own script is served, under the app's path base.</summary>
    internal const string PanelScriptPath = Prefix + "/panel.js";

    /// <summary>Set to <c>1</c> to open the panel from another machine — a phone on the LAN, a VM, a container.</summary>
    internal const string AllowRemoteVariable = "RASK_DEVTOOLS_ALLOW_REMOTE";

    private readonly DevToolsPanelTokens _tokens = new();
    private readonly Func<bool> _uiKitAvailable;

    // All set once, while the app maps its endpoints and before it serves a request; null / empty until then, and for
    // good outside Development.
    private string? _hostScriptUrl;
    private string? _panelUrl;
    private PathString _prefixUnderBase;
    private bool _allowRemote;

    // The probe this host's requests report into: set once the devtools switched on, taken back when the host stops.
    private DevToolsProbe? _installed;

    /// <summary>
    ///     The probe each request of this host carries in its flow (<see cref="RaskDevToolsHook.Probe" />), or null: before
    ///     the endpoints are mapped, outside Development, without the kit, and once the host is stopping.
    /// </summary>
    internal DevToolsProbe? Installed => Volatile.Read(ref _installed);

    /// <summary>The panel page's script, under the app's path base; null until mapped, and outside Development.</summary>
    internal string? PanelScriptUrl { get; private set; }

    /// <summary>The endpoints the container builds: the panel is on when the app carries Rask.Old.</summary>
    public DevToolsServerEndpoints()
        : this(DevToolsUiKit.IsAvailable)
    {
    }

    /// <summary>With the kit check supplied, so a test can stand in for an app without Rask.Old.</summary>
    internal DevToolsServerEndpoints(Func<bool> uiKitAvailable) => _uiKitAvailable = uiKitAvailable;

    public void MapEndpoints(IEndpointRouteBuilder endpoints, string pathBase)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        // Development only, decided once at startup. Outside it nothing is mapped and every panel request is refused as
        // not found, so to anything probing, a Debug build running in Production looks like one without the tools.
        if (endpoints.ServiceProvider.GetService<IHostEnvironment>()?.IsDevelopment() != true)
        {
            return;
        }

        // The panel is drawn with the app's own Rask.Old; the package brings none, because as a dependency it rode into
        // every Release publish of an app that never asked for it. Without the kit there is no panel to open, so the
        // devtools stay off — and say so once, instead of a pill that opens a broken frame.
        if (!_uiKitAvailable())
        {
            DevToolsUiKit.ReportMissing();
            return;
        }

        // The probe the runtime reports to, now that the devtools are on. Installed here, where both conditions were just
        // decided, for this host's requests only (DevToolsRequestFlow puts it into each one's flow), and taken back out
        // when this host stops — so another host in the process (a test run, an in-process restart) never reports into
        // this one's feeds, nor a request this host still finishes into a stopped one's.
        Volatile.Write(ref _installed, endpoints.ServiceProvider.GetRequiredService<DevToolsProbe>());
        endpoints.ServiceProvider.GetService<IHostApplicationLifetime>()?.ApplicationStopping.Register(
            () => Volatile.Write(ref _installed, null));

        // A RequestDelegate, not a minimal-API Delegate, for the reason MapRask gives for its own endpoints:
        // RequestDelegateFactory is RequiresDynamicCode, and nothing generates this library's delegates.
        var script = DevToolsScripts.LoadHost();
        endpoints.MapGet(pathBase + HostScriptPath, (RequestDelegate)(ctx =>
                Results.Text(script, "text/javascript; charset=utf-8").ExecuteAsync(ctx)))
            // The script carries nothing about anyone, and an app with a fallback authorization policy still has to
            // load its own tools — the same call the content-addressed asset endpoints make.
            .AllowAnonymous();

        // The panel page's own script, which tells the page what the panel's rows are over. Anonymous for the same reason.
        var panelScript = DevToolsScripts.LoadPanel();
        endpoints.MapGet(pathBase + PanelScriptPath, (RequestDelegate)(ctx =>
                Results.Text(panelScript, "text/javascript; charset=utf-8").ExecuteAsync(ctx)))
            .AllowAnonymous();

        PanelScriptUrl = pathBase + PanelScriptPath;
        _prefixUnderBase = new PathString(pathBase + Prefix);
        _hostScriptUrl = pathBase + HostScriptPath;
        _panelUrl = pathBase + PanelPath;
        _allowRemote = string.Equals(Environment.GetEnvironmentVariable(AllowRemoteVariable), "1", StringComparison.Ordinal);
    }

    public DevToolsPageTag? PageTag(HttpContext context, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        // Never on the devtools' own pages. The panel is a Rask page like any other; tagged, it would load its own pill
        // inside its own frame and inspect itself.
        if (_hostScriptUrl is null || context.Request.Path.StartsWithSegments(_prefixUnderBase, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return new DevToolsPageTag(
            _hostScriptUrl,
            _panelUrl + "?inspect=" + Uri.EscapeDataString(sessionId) + "&t=" + _tokens.For(sessionId));
    }

    public int? RefusePanel(HttpContext context, string path)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!Owns(path))
        {
            return null;
        }

        // Outside Development the devtools own nothing, so their pages are as absent as any other unknown path.
        if (_hostScriptUrl is null)
        {
            return StatusCodes.Status404NotFound;
        }

        // A panel shows another session's state live, so by default only this machine may open one. An unknown address
        // is not assumed to be local.
        if (!_allowRemote && !IsLoopback(context.Connection.RemoteIpAddress))
        {
            return StatusCodes.Status403Forbidden;
        }

        // The token says the panel was opened from the page the server rendered for that session. A wrong or missing
        // one is answered like a session that does not exist, so neither can be probed for.
        var query = context.Request.Query;
        if (FindInspected(
                context.RequestServices.GetRequiredService<LiveSessionStore>(),
                query["inspect"].ToString(),
                query["t"].ToString()) is not { } inspected)
        {
            return StatusCodes.Status404NotFound;
        }

        // The same binding upload and download make: the request must come from the page's own origin, and carry the
        // identity of whoever owns the inspected session.
        if (!RaskEndpointExtensions.IsSameOrigin(context.Request)
            || !RaskEndpointExtensions.MayDrive(context.User, inspected))
        {
            return StatusCodes.Status403Forbidden;
        }

        return null;
    }

    public bool CanResume(string path) => !Owns(path);

    /// <summary>
    ///     The session <paramref name="sessionId" /> names, when the devtools are on and <paramref name="token" /> is that
    ///     session's token; null otherwise. Who is asking is the caller's check.
    /// </summary>
    internal LiveSession? FindInspected(LiveSessionStore store, string? sessionId, string? token) =>
        _hostScriptUrl is not null && _tokens.Verify(sessionId, token) ? store.Get(sessionId!) : null;

    private static bool IsLoopback(IPAddress? address) => address is not null && IPAddress.IsLoopback(address);

    private static bool Owns(string? path) =>
        path is not null && new PathString(path).StartsWithSegments(Prefix, StringComparison.OrdinalIgnoreCase);
}
