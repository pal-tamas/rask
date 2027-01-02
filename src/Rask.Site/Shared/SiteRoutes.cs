using Rask.Core.Routing;

namespace Rask.Site;

/// <summary>The shared frame's addresses as this app's routes: a link to one changes the page in place.</summary>
internal static class SiteRoutes
{
    internal static RouteUrl Of(string address) => PageMeta.LinkTo(address switch
    {
        SiteAddress.Home => Routes.HomePage(),
        SiteAddress.Docs => Routes.GuidesIndexPage(),
        SiteAddress.Components => Routes.KitIndexPage(),
        SiteAddress.Blocks => Routes.BlocksPage(),
        _ => address,
    });
}
