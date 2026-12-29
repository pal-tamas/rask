using Rask.Core.Routing;

namespace Rask.Site.Features;

// Renders one guide: docs/{slug}.md, embedded and read by GuideCatalog. The slug comes straight from the
// route, so /guides/routing renders https://rask.sh/docs/guides/routing/. The narrative-guide layout — Chapters TOC, the
// prose (with any inline demos), a sticky on-this-page rail, and prev/next — all lives in GuideChrome, and
// this page is just the routed shell that supplies the slug and the document head.
[Route("guides/{slug}")]
[ParentRoute(typeof(ShowcaseLayout))]
public sealed partial class GuidePage : Component
{
    public string Slug { get; set; } = string.Empty;

    // Built from the catalog ENTRY rather than from a constant, so each guide carries its own
    // title, description and canonical. The canonical matters more here than anywhere else on the site: a
    // guide is the page most likely to be linked with a fragment or a tracking parameter, and without one a
    // crawler treats every variant as a separate page competing with the others.
    //
    // The title and description are the entry's SEARCH copy, not its sidebar title and card blurb. Those are
    // written for someone already on the site and were four words long; a search result is read by someone
    // who is not, and "IBattery — Guides — Rask" matched nothing anyone types.
    //
    // And it is an article: a section, the date git last saw its source change, and a Markdown twin.
    //
    // A slug the guide moved away from renders the guide it moved to, canonical and all — see GuideCatalog.Moved.
    protected override Component? HeadAssets =>
        GuideCatalog.Find(Current) is { } guide
            ? PageMeta.For(
                guide.SearchTitle + PageMeta.TitleSuffix,
                guide.Description,
                Routes.GuidePage(Current),
                new PageArticle(guide.Group, GuideHistory.LastModified(Current), LlmsText.MarkdownUrl(Current)))
            :
            [
                PageMeta.For(
                    Slug + PageMeta.TitleSuffix,
                    "There is no guide by this name. The Rask guides cover components, routing, forms, data, auth, "
                    + "background work and deployment in C#.",
                    Routes.GuidePage(Slug)),
                Meta.Name("robots").Content("noindex, follow")
            ];

    protected override Component? Render() => GuideChrome.Slug(Current);

    private string Current => GuideCatalog.Resolve(Slug);
}
