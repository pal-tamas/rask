using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Browser;
using Rask.Site;
using Rask.Wasm;

// Framework default is LiveDiffMode.Auto — counter increments and similar
// in-place state changes go over the wire as a handful of bytes instead of the
// whole rendered body. Open the network panel in the browser to see it.
//
// PathBase is auto-detected at boot from <base href> (rask.wasm.js's getBasePath
// export, read via JSImport in WasmHostBuilder). Publish with
// /p:RaskPathBase=/myapp to rewrite the bundled index.html's <base href> for
// sub-path deploys (GH Pages, plain static hosts). Override explicitly with
// WasmHostBuilder.CreateDefault(o => o.PathBase = "/myapp") when needed.
// CodeSample reads demo sources embedded as raksrc/{leaf} manifest resources. The WASM-only demos
// (PwaDemo, WakeLockDemo, …) live in this app assembly, not Rask.Site, so register it with
// EmbeddedSource — otherwise the lookup only sees the shared assembly and can't find them.
EmbeddedSource.RegisterAssembly(System.Reflection.Assembly.GetExecutingAssembly());

var host = WasmHostBuilder.CreateDefault();
// The HTTP demo's HttpClient fetches data/posts-1.json from the AppBundle served at
// the page origin. WasmHostBuilder.BaseAddress carries any sub-path (e.g. the GitHub
// Pages /Rask/ prefix); read it lazily inside the factory so it resolves after the
// JS module import.
host.Services.AddExampleServices(_ => new Uri(WasmHostBuilder.BaseAddress));
// Typed PWA manifest — the framework injects <link rel="manifest"> + <meta name="theme-color"> at
// boot (a data: URL with sub-path-correct absolute URLs), so there's no manifest.webmanifest to ship.
host.UsePwa(new WebAppManifest
{
    Name = "Rask WASM Showcase",
    ShortName = "Rask",
    Description = "The docs and live demos of Rask, the full-stack .NET web framework — running entirely in the browser as a WASM PWA.",
    // The same colour App's head declares. The page's tag wins in the browser either way; this is what an
    // installed app's window is tinted with, and two brand colours for one site is a mistake, not a choice.
    ThemeColor = "#7c3aed",
    BackgroundColor = "#faf9fe",
    Display = DisplayMode.Standalone,
    Icons = [new ManifestIcon("icon.svg", "any", "image/svg+xml", "any maskable")],
    Categories = ["developer", "productivity"],
    Shortcuts =
    [
        new ManifestShortcut("Browser APIs", "docs/guides/browser-apis/", ShortName: "APIs",
            Description: "Jump straight to the Browser APIs showcase")
    ]
});
// What /docs/guides/{slug} expands to at publish. A parameterised route has no path without data, so
// the prerender pass skips it — and the guides are the site, so skipping it means every guide ships to
// crawlers as an empty boot shell while the publish reports every page it knew about as written.
host.Services.AddSingleton<Rask.Core.Live.IPrerenderPaths, Rask.Site.Features.GuidePrerenderPaths>();
// The kit's pages, for the same reason.
host.Services.AddSingleton<Rask.Core.Live.IPrerenderPaths, Rask.Site.Features.Components.KitPrerenderPaths>();
host.Services.AddSingleton<Rask.Core.Live.IPrerenderPaths, Rask.Site.Pages.BlockPrerenderPaths>();
// The app frame demo's driver pages, which its drivers list links: the same reason, one demo's worth.
host.Services.AddSingleton<Rask.Core.Live.IPrerenderPaths, Rask.Site.Features.UiDocs.AppFrameDemoPrerenderPaths>();

// The docs' plain-text face for AI assistants: /llms.txt, /llms-full.txt and a .md twin beside every guide.
// Only the prerender publish sets this variable, and it is the one run with a publish directory to write
// into — a browser boot never takes this branch.
if (Environment.GetEnvironmentVariable(WasmPrerender.OutputVariable) is { Length: > 0 } publishRoot)
{
    // The publish's path base first, seeded the way the prerender pass seeds it — and only when nothing set
    // one explicitly, which is the pass's rule too. The pass applies it inside RunAsync, AFTER this line, so
    // without this a /p:RaskPathBase=/x publish wrote llms.txt against the origin root while the pages it
    // prerendered moments later advertised their Markdown twins under /x.
    if (Rask.Core.Live.LiveOptions.PathBase.Length == 0
        && Environment.GetEnvironmentVariable(WasmPrerender.PathBaseVariable) is { Length: > 0 } pathBase)
    {
        Rask.Core.Live.LiveOptions.PathBase = Rask.Core.Live.RaskPath.Normalize(pathBase);
    }

    Rask.Site.Features.LlmsText.WriteAll(publishRoot);
}

await host.Run<App>();
