using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>The bar as shadcn's own site has it: where it leads, a search, the source, light or dark.</summary>
public sealed partial class FrontBar : Component
{
    private static readonly (string Name, string To)[] Tabs =
        [("Docs", SiteAddress.Docs), ("Components", SiteAddress.Components), ("Blocks", SiteAddress.Components), ("Charts", SiteAddress.Components + "/area-charts")];

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Header.Class("app-navbar sticky top-0 z-50 w-full bg-background pt-[env(safe-area-inset-top)]")[
            Div.Class("flex h-14 items-center px-4 md:px-6 **:data-[slot=separator]:h-4! **:data-[slot=separator]:self-center!")[
                SiteBrand.Address(Address),
                Nav.Class("ml-3 hidden items-center lg:flex").Aria("label", "Site")[Tabs.Select(tab => Ui.Button.Ghost.Sm.Class("px-2.5").Key(tab.Name).Href(Address.Invoke(tab.To))[tab.Name])],
                Div.Class("ml-auto flex items-center gap-2")[
                    Ui.Button.Secondary.Sm.Class("hidden w-48 justify-start bg-muted font-normal text-muted-foreground md:flex lg:w-56 xl:w-64").Href(Address.Invoke(SiteAddress.Docs))[
                        "Search documentation...", Ui.Kbd.Class("ml-auto")["⌘K"]],
                    Ui.Separator.Vertical.Class("mx-1 hidden lg:block"),
                    Ui.Button.Ghost.Sm.Href(SiteIdentity.Repository)["GitHub"],
                    Ui.Separator.Vertical,
                    ThemeButton]]];
}
