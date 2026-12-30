using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Rask.Core.Browser;

/// <summary>
///     A Rask app is an installable web app. Say its name, colours and icons once, in one record, and the browser offers to put it
///     on the home screen, where it opens full screen. A WebAssembly app also works offline, and a server app takes push
///     notifications.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>App</term><description>Gets</description></listheader>
///         <item><term>WebAssembly</term>
///             <description>install, true offline from the service worker, push</description></item>
///         <item><term>Server</term>
///             <description>install and push. Not offline: it draws over a live connection, so a page that cannot be reached shows
///                 <c>offline.html</c>. Its install button is <c>Trigger.Install</c></description></item>
///     </list>
///     <para>
///         <c>rask new MyApp --template wasm</c> writes a manifest, an icon and the registration of the service worker;
///         <c>--no-pwa</c> leaves them out. A server app's PWA is always on.
///     </para>
///     <para><b>The manifest</b></para>
///     <para>
///         Fill in a <c>WebAppManifest</c>. In a WebAssembly app pass it to <c>host.UsePwa(manifest)</c> before <c>Run</c>; there is
///         no <c>manifest.webmanifest</c> to ship. A server app has one already, named after the app:
///         <c>app.Configure(c =&gt; c.Pwa.Configure(m =&gt; m.ThemeColor = "#512BD4"))</c>. A host wired by hand calls
///         <c>services.AddRaskPwa(manifest)</c> after <c>AddRask()</c>. Put the icons in <c>wwwroot</c>. To publish under a
///         sub-path, build with <c>dotnet publish -c Release /p:RaskPathBase=/my-repo</c>: the manifest and the worker's scope
///         follow it.
///     </para>
///     <para><b>The service worker</b></para>
///     <para>
///         <c>rask-sw.js</c> is registered by the templates. In a WebAssembly app it keeps the app shell: network first, from the
///         cache when offline, so a deep link opens. Under both hosts it shows a push notification and focuses a window on a click.
///         It keeps what is the shell and not what is private: a response marked <c>Cache-Control: no-store</c> or <c>private</c>
///         never, and a call such as <c>fetch("/api/orders")</c> only when the server marks it <c>public</c>. Rask's sign-out
///         empties the cache. Data the app must read offline belongs in
///         <see href="https://rask.sh/docs/guides/indexeddb/">IndexedDB</see>.
///     </para>
///     <para>
///         Background sync is MDN's <c>SyncManager</c> from
///         <see href="https://rask.sh/docs/guides/web-apis/">the browser's members</see>, registered at every start. The default
///         worker does not handle the <c>sync</c> event: register a worker of yours that drains your queue. Push is
///         <c>worker.PushManager.Subscribe(…)</c>, sent from <see href="https://rask.sh/docs/guides/webpush/">your server</see>.
///     </para>
///     <para><b>Your own install button</b></para>
///     <para>
///         The browser fires <c>beforeinstallprompt</c> once, at load, before any component can listen, so Rask keeps it and gives
///         it to each later <c>Window.OnBeforeInstallPrompt</c> subscriber until it is used. Show your button only after it
///         arrives, and hide it when <c>(display-mode: standalone)</c> matches. <c>Trigger.Install</c> shows the prompt inside the
///         click on every host, and <c>Window.OnAppInstalled</c> says when the reader installed.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Expecting an install button where the browser's rules are not met: a valid manifest, a service worker and HTTPS (or
///         <c>localhost</c>), and one offer per page load. iOS Safari has no install event: readers add the app from the share sheet,
///         so keep a line that says so.
///     </para>
/// </remarks>
/// <example>
///     <code lang="cs"><![CDATA[
/// var manifest = new WebAppManifest
/// {
///     Name = "My Rask App",
///     ShortName = "Rask App",
///     ThemeColor = "#512BD4",
///     Display = DisplayMode.Standalone,
///     Icons = [new ManifestIcon("icon.svg", "any", "image/svg+xml", "any maskable")],
/// };
///
/// // A WebAssembly app, before host.Run<App>().
/// host.UsePwa(manifest);
///     ]]></code>
///     <code><![CDATA[
/// public sealed partial class InstallButton : Component
/// {
///     private IAsyncDisposable? _offer;
///     private bool _offered;
///     private string? _outcome;
///
///     protected override async Task OnFirstRender()
///     {
///         if (await Window.MatchMedia("(display-mode: standalone)").Matches)
///         {
///             return;   // already installed
///         }
///
///         _offer = await Window.OnBeforeInstallPrompt(_ => _offered = true);
///     }
///
///     // Trigger.Install shows the kept prompt in the click, on every host.
///     protected override Component? Render() => _offered
///         ? Trigger.Install.Template(g => Button.Type(ButtonType.Button).Data(g)["Install app"]).OnOutcome(o => _outcome = o)
///         : P[_outcome ?? ""];
///
///     protected override async Task OnUnmount()
///     {
///         if (_offer is not null)
///         {
///             await _offer.DisposeAsync();
///         }
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="pwa" description="Make a Rask app installable: one WebAppManifest sets its name, colours and icons, for a WebAssembly app that works offline or a server app with push." title="Mobile and PWA" group="Browser &amp; devices" order="10" members="WebAppManifest" search="Installable PWA in C#: manifest, icons and offline" />
public sealed record WebAppManifest
{
    // Settable rather than init-only, so the Pwa battery can hand this to a configure delegate
    // (c.Pwa.Configure(m => m.Name = "Shop")) the way every other battery configures its options.
    // Records with init-only members cannot be mutated by an Action<T>, and a `with` expression at
    // that call site would have been a concept to learn for no gain. init -> set is source-compatible:
    // every existing object initializer still compiles.

    /// <summary>Full app name shown on the install prompt / splash screen.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <summary>Short name shown under the home-screen icon.</summary>
    [JsonPropertyName("short_name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ShortName { get; set; }

    /// <summary>Optional description.</summary>
    [JsonPropertyName("description")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Description { get; set; }

    /// <summary>Where the app opens when launched (default <c>"."</c> — the app root).</summary>
    [JsonPropertyName("start_url")]
    public string StartUrl { get; set; } = ".";

    /// <summary>Navigation scope the installed app controls (default <c>"."</c>).</summary>
    [JsonPropertyName("scope")]
    public string Scope { get; set; } = ".";

    /// <summary>Display mode (default <see cref="DisplayMode.Standalone" />).</summary>
    [JsonPropertyName("display")]
    public DisplayMode Display { get; set; } = DisplayMode.Standalone;

    /// <summary>Theme color (also emitted as <c>&lt;meta name="theme-color"&gt;</c>).</summary>
    [JsonPropertyName("theme_color")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ThemeColor { get; set; }

    /// <summary>Background color of the splash screen.</summary>
    [JsonPropertyName("background_color")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackgroundColor { get; set; }

    /// <summary>Home-screen / install icons. At least one ~192px and one ~512px icon is recommended.</summary>
    [JsonPropertyName("icons")]
    public IReadOnlyList<ManifestIcon> Icons { get; set; } = [];

    /// <summary>App category hints for stores/launchers, e.g. <c>["productivity", "utilities"]</c>.</summary>
    [JsonPropertyName("categories")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Categories { get; set; }

    /// <summary>Preferred orientation when installed (unset = no preference).</summary>
    [JsonPropertyName("orientation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ManifestOrientation? Orientation { get; set; }

    /// <summary>Ordered fallback display modes tried before <see cref="Display" /> (e.g. window-controls-overlay).</summary>
    [JsonPropertyName("display_override")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DisplayOverrideMode>? DisplayOverride { get; set; }

    /// <summary>Home-screen / jump-list shortcuts into specific app sections.</summary>
    [JsonPropertyName("shortcuts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ManifestShortcut>? Shortcuts { get; set; }

    /// <summary>Screenshots shown in the richer install / app-store UI.</summary>
    [JsonPropertyName("screenshots")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ManifestScreenshot>? Screenshots { get; set; }

    /// <summary>Registers the app as an OS share target (receive shared title/text/url).</summary>
    [JsonPropertyName("share_target")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShareTarget? ShareTarget { get; set; }

    /// <summary>File-type associations so the OS can launch the app to open matching files.</summary>
    [JsonPropertyName("file_handlers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FileHandler>? FileHandlers { get; set; }

    /// <summary>Serializes this manifest to its JSON form (omitting unset members).</summary>
    /// <remarks>
    ///     Relative URLs (<see cref="StartUrl" />, <see cref="Scope" />, icon <c>src</c>, …) are left
    ///     verbatim — the WASM host resolves them against the page's <c>&lt;base&gt;</c> at boot. When the
    ///     manifest is served from its own URL (the Server host), use <see cref="ToJson(string)" /> so those
    ///     relative URLs are rooted at the app's base path instead.
    /// </remarks>
    public string ToJson() => JsonSerializer.Serialize(this, RaskManifestJsonContext.Default.WebAppManifest);

    /// <summary>
    ///     Serializes this manifest to JSON with all relative URLs rewritten to <paramref name="basePath" />-rooted
    ///     absolute paths. A web app manifest's URL members resolve relative to the <em>manifest's</em> URL, so a
    ///     manifest served from a dedicated endpoint (rather than injected into the page) must carry absolute paths
    ///     or <c>start_url</c>/<c>scope</c>/icons would resolve against the endpoint path and break. This is the
    ///     server-side analogue of the WASM host's boot-time <c>abs()</c> step.
    /// </summary>
    /// <param name="basePath">
    ///     The app's base path (e.g. the Server host's <c>PathBase</c>): <c>""</c> for a root deploy or
    ///     <c>"/app"</c> for a sub-path deploy. Absolute URLs (scheme-qualified, protocol-relative, or already
    ///     rooted at <c>/</c>) are left untouched.
    /// </param>
    public string ToJson(string basePath)
    {
        var root = basePath switch
        {
            null or "" => "/",
            _ when basePath.EndsWith('/') => basePath,
            _ => basePath + "/",
        };
        var node = JsonNode.Parse(ToJson())!.AsObject();

        Reroot(node, "start_url", root);
        Reroot(node, "scope", root);
        RerootArraySrc(node, "icons", root);
        RerootArraySrc(node, "screenshots", root);
        if (node["shortcuts"] is JsonArray shortcuts)
        {
            foreach (var shortcut in shortcuts.OfType<JsonObject>())
            {
                Reroot(shortcut, "url", root);
                RerootArraySrc(shortcut, "icons", root);
            }
        }

        if (node["share_target"] is JsonObject shareTarget)
        {
            Reroot(shareTarget, "action", root);
        }

        if (node["file_handlers"] is JsonArray handlers)
        {
            foreach (var handler in handlers.OfType<JsonObject>())
            {
                Reroot(handler, "action", root);
            }
        }

        return node.ToJsonString();
    }

    private static void RerootArraySrc(JsonObject parent, string arrayKey, string root)
    {
        if (parent[arrayKey] is JsonArray array)
        {
            foreach (var item in array.OfType<JsonObject>())
            {
                Reroot(item, "src", root);
            }
        }
    }

    private static void Reroot(JsonObject obj, string key, string root)
    {
        if (obj[key]?.GetValue<string>() is { } url && Resolve(url, root) is { } resolved)
        {
            obj[key] = resolved;
        }
    }

    // Never fetched: only there so a relative path has something absolute to resolve against.
    private const string PlaceholderOrigin = "https://_";

    /// <summary>Resolves <paramref name="url" /> against <paramref name="root" />, mirroring <c>new URL(url, root)</c>.</summary>
    private static string? Resolve(string url, string root)
    {
        if (string.IsNullOrEmpty(url) || url.StartsWith('/') || url.Contains("://", StringComparison.Ordinal))
        {
            return null; // already absolute / host-rooted — leave untouched (matches the WASM abs())
        }

        // A placeholder origin lets Uri do the "." / nested-segment resolution; we keep only the path.
        var resolved = new Uri(new Uri(PlaceholderOrigin + root, UriKind.Absolute), url);
        return resolved.PathAndQuery;
    }
}
