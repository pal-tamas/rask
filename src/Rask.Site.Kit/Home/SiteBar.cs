using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>The site's bar over a page drawn with the kit alone.</summary>
public sealed partial class SiteBar : Component
{
    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Header.Class("app-navbar sticky top-0 z-30 bg-background/85 pt-[env(safe-area-inset-top)] backdrop-blur-md")[
            Div.Class("mx-auto flex h-13 max-w-[80rem] items-center justify-between pr-2 pl-4 lg:h-14 lg:px-6")[SiteBrand.Address(Address), SiteTabs.Address(Address)]];
}
