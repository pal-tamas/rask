using System.Globalization;
using Rask.Core.Routing;
using Rask.Site.Frame;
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
            ? PageMeta.For(page.SearchTitle + PageMeta.TitleSuffix, page.SearchDescription, Routes.KitComponentPage(Name))
            : [PageMeta.For(Name + PageMeta.TitleSuffix, "The kit has no component by this name. Every component of Rask.Ui is listed with its examples on the page of components.", Routes.KitComponentPage(Name)), Meta.Name("robots").Content("noindex, follow")];

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (KitPages.Find(Name) is not { } page)
        {
            return SiteNotFound.Path(SiteAddress.Component(Name)).Address(SiteRoutes.Of);
        }

        // The examples run from the start; the text between them, and the code under each, is fetched as a reader moves here, and is drawn by the app only where it has it.
        var address = SiteAddress.Component(Name);
        var written = PageTexts.AreFetched ? null : KitLayout.Write(Name, KitDocs.Page, KitDocs.View);
        var parts = new List<Component>();
        for (var at = 0; at <= page.Examples.Count; at++)
        {
            parts.Add(PagePiece.Key(address + "~" + at.ToString(CultureInfo.InvariantCulture)).Address(address).Name(at.ToString(CultureInfo.InvariantCulture)).Written(written is null ? null : Gap(written.Gaps[at])));
            if (at < page.Examples.Count)
            {
                var code = PagePiece.Key(address + "~c" + at.ToString(CultureInfo.InvariantCulture)).Address(address).Name($"c{at.ToString(CultureInfo.InvariantCulture)}").Written(written is null ? null : KitLayout.Code(written.Examples[at]));
                parts.Add(KitLayout.Example(Name, at, KitDocs.View, code));
            }
        }

        var index = KitPages.All.TakeWhile(other => !ReferenceEquals(other, page)).Count();
        var (before, after) = (index > 0 ? KitPages.All[index - 1] : null, index < KitPages.All.Count - 1 ? KitPages.All[index + 1] : null);
        return PublishedArticle.Key(address).Title(page.Title).Lead(page.Description).Address(address).Plain(true)
            .Before(before is null ? null : new SiteLink(before.Title, SiteAddress.Component(before.Address))).After(after is null ? null : new SiteLink(after.Title, SiteAddress.Component(after.Address)))
            .Headings(PageTexts.AreFetched ? null : [.. page.Headings.Select(static h => new SiteHeading(h.Level, h.Id, h.Text))])
            .Layout(Div.Class("flex min-w-0 flex-col gap-6 text-[0.9375rem] [&>[data-rask-opaque]:empty]:hidden")[parts.ToArray()]);
    }

    // A stretch with nothing in it leaves nothing, for the page hides what is empty.
    private static Component Gap(Component[] blocks) => blocks.Length == 0 ? Raw.Value("") : Div.Class("flex flex-col gap-6")[blocks];
}
