using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>The UI tab: the site's bar over the kit's pages and their menu.</summary>
/// <remarks>What stands inside <c>data-kit</c> is drawn by the kit's sheet (src/Rask.Site.Kit/Styles/kit.css), and nothing else is.</remarks>
[Route("/ui/components")]
public sealed partial class KitDocsLayout : Component
{
    /// <inheritdoc />
    protected override Component? HeadAssets => Script.Src(MenuSearch.Script).Defer(true);

    /// <inheritdoc />
    protected override Component? Render() =>
    [
        SiteHeader.FullBleed(true).Current(SiteAddress.Components),
        Div.Data("kit", "")[Main.Class("min-h-[calc(100svh-var(--nav-h))] bg-background text-foreground").Id("main")[KitFrame.Address(KitDocs.Page)[Outlet]]]
    ];
}
