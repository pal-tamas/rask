using Rask.Core.Routing;
using Rask.Site.Frame;

namespace Rask.Site;

/// <summary>The documentation's bar: the site's own (src/Rask.Site.Frame), with the sidebar's button before it.</summary>
/// <remarks>
///     Its ground is this app's, which still draws with Rask.Old; what stands in it is the kit's of today and stands inside <c>data-kit</c>, where that
///     kit's sheet reaches.
/// </remarks>
internal sealed partial class SiteHeader : Component
{
    /// <summary>What stands before the name: the sidebar's button.</summary>
    public Component? Leading { get; set; }

    /// <summary>Whether the bar is as wide as the window, for a page with a sidebar beside it.</summary>
    public required bool FullBleed { get; set; }

    /// <summary>The part of the site the page belongs to: <see cref="SiteAddress.Docs" /> or <see cref="SiteAddress.Components" />.</summary>
    public string? Current { get; set; }

    // env(safe-area-inset-top) is 0 where there is no notch. The row is 4rem either way: --nav-h (global.css), which the sidebar clears.
    private const string Bar =
        "app-navbar sticky top-0 z-50 border-b border-zinc-200 dark:border-white/10 bg-white/85 dark:bg-zinc-800/85 text-zinc-800 dark:text-white backdrop-blur "
        + "pt-[env(safe-area-inset-top)]";

    private const string Row = "flex h-16 items-center justify-between gap-3";

    private const string WrapRow = SiteLayout.Wrap + " " + Row;

    private const string FullBleedRow = SiteLayout.FullBleed + " " + Row;

    protected override Component? Render() =>
        Header.Class(Bar)[
            Div.Class(FullBleed ? FullBleedRow : WrapRow)[
                Div.Class("flex min-w-0 items-center gap-2")[
                    Leading,
                    Div.Data("kit", "")[SiteBrand],
                    // The version is a statement about the build, not a second name for the front door.
                    Ui.Badge.Class("max-sm:hidden")[$"v{SiteIdentity.Version}"]],
                Div.Class("shrink-0").Data("kit", "")[SiteTabs.Current(Current).Address(Route)]]];

    /// <summary>A shared address as this app's route, so the page changes in place.</summary>
    internal static RouteUrl Route(string address) => PageMeta.LinkTo(address switch
    {
        SiteAddress.Docs => Routes.GuidesIndexPage(),
        SiteAddress.Components => Routes.KitIndexPage(),
        _ => address,
    });
}
