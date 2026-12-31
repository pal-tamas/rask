using Rask.Core.Routing;

namespace Rask.Site;

/// <summary>The addresses the site's two apps share, as this app's routes: a link to one changes the page in place.</summary>
internal static class SiteRoutes
{
    internal static RouteUrl Of(string address) => PageMeta.LinkTo(address switch
    {
        SiteAddress.Docs => Routes.GuidesIndexPage(),
        SiteAddress.Components => Routes.KitIndexPage(),
        _ => address,
    });
}
