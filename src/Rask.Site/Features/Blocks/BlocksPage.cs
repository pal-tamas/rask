using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Pages;

/// <summary>shadcn's blocks in C#: the featured ones.</summary>
[Route("/blocks")]
public sealed partial class BlocksPage : Component
{
    /// <inheritdoc />
    protected override Component? HeadAssets => PageMeta.For("Blocks for a C# web app" + PageMeta.TitleSuffix,
        "shadcn/ui's blocks in C#: whole sidebar, login and signup pages to preview at three widths and to copy, drawn with Rask.Ui.", Routes.BlocksPage());

    /// <inheritdoc />
    protected override Component? Render() => Div.Data("kit", "")[
        BlocksView.Address(SiteRoutes.Of).Of(At).Alone(Alone)];

    /// <summary>Where the blocks of a kind are; the featured ones for none.</summary>
    internal static RouteUrl At(string? kind) => PageMeta.LinkTo(kind is null ? Routes.BlocksPage() : Routes.BlocksOfKindPage(kind));

    /// <summary>Where a block has the window to itself.</summary>
    internal static RouteUrl Alone(string name) => PageMeta.LinkTo(Routes.BlockPage(name));
}
