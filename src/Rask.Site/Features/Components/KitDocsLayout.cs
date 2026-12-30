using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>The UI tab: the site's bar over the kit's pages and their menu.</summary>
[Route("/ui/components")]
public sealed partial class KitDocsLayout : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
    [
        SiteHeader.FullBleed(true).UiTabCurrent(true),
        Main.Class("bg-background text-foreground").Id("main")[KitFrame.Address(KitDocs.Page)[Outlet]]
    ];
}
