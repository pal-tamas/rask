using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Features;

// Renders one guide: docs/{slug}.md, embedded and read by GuideCatalog. The slug comes straight from the
// route, so /guides/routing renders https://rask.sh/docs/routing/. The narrative-guide layout — Chapters TOC, the
// prose (with any inline demos), a sticky on-this-page rail, and prev/next — all lives in GuideChrome, and
// this page is just the routed shell that supplies the slug and the document head.
[Route("{slug}")]
[ParentRoute(typeof(DocsLayout))]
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
    protected override Component? HeadAssets =>
        GuideCatalog.Find(Slug) is { } guide
            ? PageMeta.For(
                guide.SearchTitle + PageMeta.TitleSuffix,
                guide.Description,
                Routes.GuidePage(Slug),
                new PageArticle(guide.Group, GuideHistory.LastModified(Slug), LlmsText.MarkdownUrl(Slug)))
            :
            [
                PageMeta.For(
                    Slug + PageMeta.TitleSuffix,
                    "There is no guide by this name. The Rask guides cover components, routing, forms, data, auth, "
                    + "background work and deployment in C#.",
                    Routes.GuidePage(Slug)),
                Meta.Name("robots").Content("noindex, follow")
            ];

    protected override Component? Render()
    {
        var source = GuideCatalog.ReadMarkdown(Slug);
        if (source is null || GuideCatalog.Find(Slug) is not { } guide)
        {
            return SiteNotFound.Path(SiteAddress.Guide(Slug)).Address(SiteRoutes.Of);
        }

        // The title stands over the page, so the guide's own "# Title" line is not said twice; the sections are counted without it.
        source = System.Text.RegularExpressions.Regex.Replace(source, "\\A\\s*# [^\\n]*\\n", "", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
        // The lead stands under the title, so a body that begins with it does not say it again.
        var bare = source.TrimStart();
        if (bare.StartsWith(guide.Blurb, StringComparison.Ordinal))
        {
            source = bare[guide.Blurb.Length..].TrimStart(' ').TrimStart('\n');
        }

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var menu = SiteMenus.Groups().SelectMany(static group => group.Links).ToList();
        var at = menu.FindIndex(link => string.Equals(link.Address, SiteAddress.Guide(Slug), StringComparison.Ordinal));
        return DocArticle.Title(guide.Title).Lead(guide.Blurb).Address(SiteAddress.Guide(Slug)).Link(SiteRoutes.Of)
            .Headings([.. global::Rask.Site.Markdown.Headings(source).Where(static heading => heading.Level <= 3).Select(static heading => new SiteHeading(heading.Level, heading.Id, heading.Text))])
            .Before(at > 0 ? menu[at - 1] : null).After(at >= 0 && at < menu.Count - 1 ? menu[at + 1] : null)[
            DocBody.Markdown(source).Prose(text => global::Rask.Site.Markdown.RenderProse(text, GuideCatalog.SourcePath(Slug), ids))];
    }
}
