using Rask.Core.Live;

namespace Rask.Site.Home;

public sealed partial class App(RouteState route) : Component
{
    private static HTMLLinkElement Font(string file) =>
        Link.Rel("preload").Type("font/woff2").Href($"{LiveOptions.PathBase}/fonts/{file}").As("font").CrossOrigin(CrossOrigin.Anonymous);

    protected override Component? HeadAssets =>
    [
        Title[SiteIdentity.Title],
        Meta.Charset("utf-8"),
        Meta.Name("viewport").Content("width=device-width, initial-scale=1, viewport-fit=cover"),
        Meta.Name("theme-color").Media("(prefers-color-scheme: light)").Content("#ffffff"),
        Meta.Name("theme-color").Media("(prefers-color-scheme: dark)").Content("#0a0a0a"),
        // The page of the file has an address of its own, as the file says. Nobody is to find it there: it stands on the home page.
        string.Equals(route.Path, SiteAddress.Home, StringComparison.Ordinal) ? null : Meta.Name("robots").Content("noindex"),
        AppearanceScript,
        Link.Rel("icon").Type("image/svg+xml").Href(LiveOptions.PathBase + "/icon.svg"),
        Font("inter-latin.woff2"),
        Font("jetbrains-mono-latin.woff2"),
        // With the version of the build: the host lets a browser keep a file for ten minutes, and a page must not meet the script of the one before.
        Script.Src($"{LiveOptions.PathBase}/home.js?v={Uri.EscapeDataString(SiteIdentity.Version)}").Defer(true)
    ];

    protected override string? BodyClass => "bg-background text-foreground antialiased";

    protected override Component? Render() => Router;
}
