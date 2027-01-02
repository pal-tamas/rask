using Rask.Core.Routing;
using Rask.Site.Frame;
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
    protected override Component? Render()
    {
        var intro = KitPages.Introduction;
        var after = KitPages.All.FirstOrDefault(static page => page.IsComponent);
        return PublishedArticle.Key(SiteAddress.Components).Title(intro.Title).Lead(intro.Description).Address(SiteAddress.Components).Plain(true)
            .After(after is null ? null : new SiteLink(after.Title, SiteAddress.Components + "/" + after.Address))
            .Written(PageTexts.AreFetched ? null : Written(intro))
            .Under(
                Div.Class("flex flex-col gap-6")[
                    H2.Class("mt-10 text-xl font-medium tracking-tight").Id("components")["Components"],
                    Ul.Class("grid gap-x-8 gap-y-3 sm:grid-cols-2 md:grid-cols-3")[
                        KitPages.All.Where(static page => page.IsComponent).Select(page => Li.Key(page.Address)[Ui.Button.Link.Class("h-auto p-0 text-base").Href(KitDocs.Page(page.Address))[page.Title]])]]);
    }

    // The text of the kit's first page, and its sections with the list of components after them.
    private static (Component Text, IReadOnlyList<SiteHeading> Headings) Written(KitPageEntry intro) =>
        (KitDocument.Name(intro.Address).Markdown(KitPages.Body(intro.Address)).Address(KitDocs.Page).View(KitDocs.Page),
            [.. intro.Headings.Select(static h => new SiteHeading(h.Level, h.Id, h.Text)), new SiteHeading(2, "components", "Components")]);
}
