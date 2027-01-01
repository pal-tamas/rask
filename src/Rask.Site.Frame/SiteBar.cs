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

    /// <summary>The part of the site the page belongs to: <see cref="SiteAddress.Docs" />, <see cref="SiteAddress.Components" /> or <see cref="SiteAddress.Charts" />. Unset, none.</summary>
    public string? Current { get; set; }

    /// <summary>Whether the page has the left menu (<see cref="SiteMenu" />), which a phone opens with a button before the name.</summary>
    public bool Menu { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Header.Class("app-navbar sticky top-0 z-50 w-full bg-background pt-[env(safe-area-inset-top)]")[
            Div.Class("flex h-14 items-center px-4 md:px-6 **:data-[slot=separator]:h-4! **:data-[slot=separator]:self-center!")[
                Menu
                    ? Ui.Button.Ghost.Icon.Class("mr-1 -ml-2 lg:hidden").Data("menu-toggle", "").Aria(("label", "Menu"), ("controls", SiteAddress.MenuElement), ("expanded", "false"))[Lucide.Menu]
                    : null,
                SiteBrand.Address(Address),
                Nav.Class("ml-3 hidden items-center lg:flex").Aria("label", "Site")[
                    Link("Docs", SiteAddress.Docs),
                    Link("Components", SiteAddress.Components),
                    Link("Charts", SiteAddress.Charts)],
                Div.Class("ml-auto flex items-center gap-2")[
                    Ui.Button.Secondary.Sm.Class("hidden w-48 justify-start bg-muted font-normal text-muted-foreground md:flex lg:w-56 xl:w-64").Data("search", "").Href(Address(SiteAddress.Docs))[
                        "Search documentation...", Ui.Kbd.Class("ml-auto")["⌘K"]],
                    Ui.Button.Ghost.Icon.Class("md:hidden").Data("search", "").Aria("label", "Search").Href(Address(SiteAddress.Docs))[Lucide.Search],
                    Ui.Separator.Vertical.Class("mx-1 hidden lg:block"),
                    Ui.Button.Ghost.Sm.Class("hidden sm:inline-flex").Href(SiteIdentity.Repository)["GitHub"],
                    Ui.Separator.Vertical.Class("hidden sm:block"),
                    ThemeButton]],
            SiteSearch];

    private Component Link(string name, string address)
    {
        var tab = Ui.Button.Ghost.Sm.Class(Tab).Href(Address(address));
        return string.Equals(Current, address, StringComparison.Ordinal) ? tab.Aria("current", "page").Class(Tab, "bg-muted")[name] : tab[name];
    }
}
