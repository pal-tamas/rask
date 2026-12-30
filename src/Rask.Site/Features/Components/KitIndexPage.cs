using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>The UI tab's front page: what the kit is, and every component of it.</summary>
[Route("")]
[ParentRoute(typeof(KitDocsLayout))]
public sealed partial class KitIndexPage : Component
{
    /// <inheritdoc />
    protected override Component? HeadAssets => PageMeta.For(
        KitPages.Introduction.SearchTitle + PageMeta.TitleSuffix, KitPages.Introduction.SearchDescription, Routes.KitIndexPage());

    /// <inheritdoc />
    protected override Component? Render() => KitIndex.Address(KitDocs.Page);
}
