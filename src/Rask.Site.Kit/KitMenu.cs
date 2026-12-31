namespace Rask.Site.Kit;

/// <summary>The menu of the kit's pages, with a search over their names, what they are and their sections: "delete" finds Alert Dialog.</summary>
public sealed partial class KitMenu : Component
{
    // The menu stands on the page twice, beside it and in the phone's sheet, so the search has an id of its own in each.
    private readonly string _search = ElementRef.New().Id;

    private string Typed { get; set; } = "";

    /// <summary>The address of a page of the kit by its name.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    protected override Component? Render()
    {
        var found = KitPages.Search(Typed);
        return Div.Class("flex min-h-0 flex-col gap-3")[
            Ui.Field[
                Ui.FieldLabel.For(_search).Class("sr-only")["Search components"],
                Ui.InputGroup[Ui.InputGroupInput.Bind(() => Typed).Id(_search).Live().Placeholder("Search components…"), Ui.InputGroupAddon[Lucide.Search]]
            ],
            found.Count == 0
                ? P.Class("px-2 text-sm text-muted-foreground").Role("status")["No component matches."]
                : found.GroupBy(static page => page.Group, StringComparer.Ordinal).OrderByDescending(group => string.Equals(group.Key, KitPages.All[0].Group, StringComparison.Ordinal)).Select(group => Div.Key(group.Key).Class("flex flex-col gap-1")[
                    P.Class("px-2 text-xs font-medium text-muted-foreground")[group.Key],
                    Ul.Class("flex flex-col gap-0.5")[group.Select(page => Li.Key(page.Address)[
                        NavLink.Href(Address.Invoke(page.Address)).Class("block rounded-md px-2 py-1 text-sm text-foreground no-underline hover:bg-accent [&.active]:bg-accent [&.active]:font-medium")[page.Title]])]])
        ];
    }
}
