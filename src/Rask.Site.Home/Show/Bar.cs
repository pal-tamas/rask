using Rask.Site.Frame;

namespace Rask.Site.Home;

/// <summary>The site's bar, over this page's own ground.</summary>
internal sealed partial class Bar : Component
{
    protected override Component? Render() =>
        Header.Class("app-navbar sticky top-0 z-30 bg-background/85 pt-[env(safe-area-inset-top)] backdrop-blur-md")[
            Div.Class("mx-auto flex h-13 max-w-[80rem] items-center justify-between pr-2 pl-4 lg:h-14 lg:px-6")[SiteBrand, SiteTabs.Address(SiteAddress.Link)]];
}
