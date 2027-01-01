using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>A page of the kit: what the component is, the text and the examples, its sections beside them, and the pages before and after it.</summary>
public sealed partial class KitPage : Component
{
    /// <summary>Which one: <c>button</c>.</summary>
    public required string Name { get; set; }

    /// <summary>The address of a page of the kit by its name.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>The address of an example alone, for one that needs a window of its own.</summary>
    public required Func<string, RouteUrl> View { get; set; }

    protected override Component? Render()
    {
        if (KitPages.Find(Name) is not { } page)
        {
            return Ui.Empty[Ui.EmptyHeader[Ui.EmptyMedia.Icon[Lucide.Search], Ui.EmptyTitle["No page of that name"], Ui.EmptyDescription["The kit has no component called ", Markup.Code[Name], "."]]];
        }

        var at = KitPages.All.TakeWhile(other => !ReferenceEquals(other, page)).Count();
        var (before, after) = (at > 0 ? KitPages.All[at - 1] : null, at < KitPages.All.Count - 1 ? KitPages.All[at + 1] : null);
        return DocArticle.Title(page.Title).Lead(page.Description).Address(Address.Invoke(Name).ToString()).Link(Address)
            .Headings([.. page.Headings.Select(static h => new SiteHeading(h.Level, h.Id, h.Text))]).Plain(true)
            .Before(before is null ? null : new SiteLink(before.Title, before.Address)).After(after is null ? null : new SiteLink(after.Title, after.Address))[
            KitDocument.Name(Name).Markdown(KitPages.Body(Name)).Address(Address).View(View)];
    }
}
