using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>A component of the kit: shadcn's page of it, in C#.</summary>
[Route("{name}")]
[ParentRoute(typeof(KitDocsLayout))]
public sealed partial class KitComponentPage : Component
{
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override Component? HeadAssets =>
        KitPages.Find(Name) is { } page
            ? PageMeta.For(KitDocs.SearchTitle(page) + PageMeta.TitleSuffix, KitDocs.SearchDescription(page), Routes.KitComponentPage(Name))
            : [PageMeta.For(Name + PageMeta.TitleSuffix, "The kit has no component by this name. Every component of Rask.Ui is listed with its examples on the page of components.", Routes.KitComponentPage(Name)), Meta.Name("robots").Content("noindex, follow")];

    /// <inheritdoc />
    protected override Component? Render() => KitPage.Name(Name).Address(KitDocs.Page).View(KitDocs.View);
}
