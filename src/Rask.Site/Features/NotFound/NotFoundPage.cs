using Rask.Core.Routing;
using Rask.Site.Frame;

namespace Rask.Site.Features;

// No [ParentRoute], deliberately. It used to nest under ShowcaseLayout, which was fine while that
// layout was rooted at "/" and therefore covered the whole app. The layout sits at /docs now, so a
// nested catch-all would only answer inside /docs — every unknown URL at the site root would match
// nothing and render an empty document, which is worse than a 404 because nothing says so.
[NotFound]
public sealed partial class NotFoundPage(RouteState route) : Component
{
    // No canonical, and noindex. This one component answers EVERY unknown URL on the site, so a
    // canonical would point thousands of addresses at one page — and a 404 that a crawler indexes is a
    // page competing in search results with the content the visitor was looking for. Deliberately not
    // PageMeta.For, whose whole job is the canonical this page must not have.
    protected override Component? HeadAssets =>
    [
        Title["Not found — Rask"],
        Meta.Name("robots").Content("noindex, follow"),
    ];

    // Its own <main>, for it has no layout: it answers any address of the site.
    protected override Component? Render() =>
    [
        Div.Data("kit", "")[SiteBar.Address(SiteRoutes.Of).Menu(false)],
        Div.Data("kit", "")[Div.Class("flex min-h-[calc(100svh-4rem)] flex-col bg-background text-foreground")[
            Main.Class("flex flex-1 flex-col")[SiteNotFound.Path(route.Path).Address(SiteRoutes.Of)],
            SiteFoot.Address(SiteRoutes.Of)]]
    ];
}
