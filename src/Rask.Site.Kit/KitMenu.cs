namespace Rask.Site.Kit;

/// <summary>The menu of the kit's pages, with a search over their names, what they are and their sections: "loading indicator" finds Spinner.</summary>
/// <remarks>Every page is in it. What the search leaves out is hidden by the site's menus.js, so a page needs no app started for its menu.</remarks>
public sealed partial class KitMenu : Component
{
    // The menu stands on the page twice, beside it and in the phone's sheet, so the search has an id of its own in each.
    private readonly string _search = ElementRef.New().Id;

    /// <summary>The address of a page of the kit by its name.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>Whether its links carry what they are found by beside their names. One menu of a page does, for both.</summary>
    public bool? Words { get; set; }

    protected override Component? Render() =>
        Div.Class("kit-menu flex min-h-0 flex-col gap-3")[
            Ui.Field[
                Ui.FieldLabel.For(_search).Class("sr-only")["Search components"],
                Ui.InputGroup[Ui.InputGroupInput.Id(_search).Placeholder("Search components…"), Ui.InputGroupAddon[Lucide.Search]]
            ],
            P.Key("none").Hidden(true).Class("menu-empty px-2 text-sm text-muted-foreground").Role("status")["No component matches."],
            KitPages.All.GroupBy(static page => page.Group, StringComparer.Ordinal).Select(group => Div.Key(group.Key).Class("menu-group flex flex-col gap-1")[
                P.Class("px-2 text-xs font-medium text-muted-foreground")[group.Key],
                Ul.Class("flex flex-col gap-0.5")[group.Select(page => Li.Key(page.Address)[
                    NavLink.Href(Address.Invoke(page.Address)).Data("words", Words == true ? KitPages.Words(page) : null).Class("block rounded-md px-2 py-1 text-sm text-foreground no-underline hover:bg-accent [&.active]:bg-accent [&.active]:font-medium")[page.Title]])]])
        ];
}
