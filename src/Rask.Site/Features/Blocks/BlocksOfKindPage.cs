using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Pages;

/// <summary>All of shadcn's blocks of a kind, in C#.</summary>
[Route("/blocks/{kind}")]
public sealed partial class BlocksOfKindPage : Component
{
    /// <summary>What they are for: <c>login</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override Component? HeadAssets => PageMeta.For($"{Name} pages in C#" + PageMeta.TitleSuffix,
        $"Every {Kind} block of shadcn/ui in C#: preview it at three widths, copy its files into your app, and make it your own.", Routes.BlocksOfKindPage(Kind));

    /// <inheritdoc />
    protected override Component? Render() => Div.Data("kit", "")[
        BlocksView.Address(SiteRoutes.Of).Of(BlocksPage.At).Alone(BlocksPage.Alone).Kind(Kind)];

    private string Name => Kind.Length == 0 ? "Block" : char.ToUpperInvariant(Kind[0]) + Kind[1..];
}
