namespace Rask.Site.Frame;

/// <summary>
///     The bar every page of the site stands under, as shadcn's own site has it: where it leads, the search, the source, light or dark. With
///     <see cref="Menu" /> a button opens the left menu on a phone.
/// </summary>
public sealed partial class SiteBar : Component
{
    private const string Tab = "px-2.5";

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>The part of the site the page belongs to: <see cref="SiteAddress.Docs" />, <see cref="SiteAddress.Components" />, <see cref="SiteAddress.Blocks" /> or <see cref="SiteAddress.Charts" />. Unset, none.</summary>
    public string? Current { get; set; }

    /// <summary>Whether the page has the left menu (<see cref="SiteMenu" />). The button before the name, on a phone, opens it; without it, the button opens where the tabs lead.</summary>
    public bool Menu { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Header.Class("app-navbar sticky top-0 z-50 w-full bg-background pt-[env(safe-area-inset-top)]")[
            Div.Class("flex h-14 items-center px-4 md:px-6 **:data-[slot=separator]:h-4! **:data-[slot=separator]:self-center!")[
                Ui.Button.Ghost.Icon.Class("mr-1 -ml-2 lg:hidden").Data("menu-toggle", "")
                    .Aria(("label", "Menu"), ("controls", Menu ? SiteAddress.MenuElement : SiteAddress.TabsElement), ("expanded", "false"))[Lucide.Menu],
                SiteBrand.Address(Address),
                Nav.Class("ml-3 hidden items-center lg:flex").Aria("label", "Site")[
                    Tabs.Select(tab => Link(tab.Name, tab.Address)).ToArray()],
                Div.Class("ml-auto flex items-center gap-2")[
                    Ui.Button.Secondary.Sm.Class("hidden w-48 justify-start bg-muted font-normal text-muted-foreground md:flex lg:w-56 xl:w-64").Data("search", "").Href(Address(SiteAddress.Docs))[
                        "Search documentation...", Ui.Kbd.Class("ml-auto")["⌘K"]],
                    Ui.Button.Ghost.Icon.Class("md:hidden").Data("search", "").Aria("label", "Search").Href(Address(SiteAddress.Docs))[Lucide.Search],
                    Ui.Separator.Vertical.Class("mx-1 hidden lg:block"),
                    Ui.Button.Ghost.Sm.Class("hidden sm:inline-flex").Href(SiteIdentity.Repository)["GitHub"],
                    Ui.Separator.Vertical.Class("hidden sm:block"),
                    ThemeButton]],
            Menu ? null : PhoneTabs(),
            SiteSearch];

    // A page without the left menu: the button opens where the tabs lead, which the bar hides on a phone.
    private Component PhoneTabs() =>
        Nav.Id(SiteAddress.TabsElement).Aria("label", "Site").Class("fixed inset-x-0 top-14 bottom-0 z-40 hidden overflow-auto bg-background px-4 pt-2 pb-10 in-data-menu-open:block lg:hidden")[
            Tabs.Select(tab => NavLink.Key(tab.Address).Href(Address(tab.Address)).Class("block rounded-md px-2 py-2 text-base text-foreground no-underline hover:bg-muted/60")[tab.Name]).ToArray()];

    private static readonly (string Name, string Address)[] Tabs =
        [("Docs", SiteAddress.Docs), ("Components", SiteAddress.Components), ("Blocks", SiteAddress.Blocks), ("Charts", SiteAddress.Charts)];

    private Component Link(string name, string address)
    {
        var tab = Ui.Button.Ghost.Sm.Class(Tab).Href(Address(address));
        return string.Equals(Current, address, StringComparison.Ordinal) ? tab.Aria("current", "page").Class("bg-muted")[name] : tab[name];
    }
}
