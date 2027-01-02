namespace Rask.Site.Frame;

/// <summary>
///     The left menu of the documentation: the groups of pages under their headings, the page being read marked. On a phone it is the same element, shown
///     over the page while the bar's menu button is pressed (<see cref="SiteBar" />); no script but the bar's.
/// </summary>
public sealed partial class SiteMenu : Component
{
    /// <summary>The groups, in the order they are read.</summary>
    public required IReadOnlyList<SiteMenuGroup> Groups { get; set; }

    /// <summary>The address of the page being read, as the groups' links write it. Unset, none is marked.</summary>
    public string? Current { get; set; }

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Nav.Id(SiteAddress.MenuElement).Aria("label", "Documentation").Class(
            "fixed inset-x-0 top-14 bottom-0 z-40 hidden overflow-auto bg-background px-4 pt-2 pb-10 in-data-menu-open:block "
            + "lg:sticky lg:z-auto lg:block lg:h-[calc(100svh-3.5rem)] lg:w-64 lg:shrink-0 lg:bg-transparent lg:px-0 lg:pt-6 lg:pr-4 lg:pb-8")[
            Groups.Select((group, i) => Div.Key(group.Title)[
                P.Class(i == 0 ? "px-2 pt-1 pb-1 text-xs text-muted-foreground" : "px-2 pt-6 pb-1 text-xs text-muted-foreground")[group.Title],
                Ul[group.Links.Select(Item)]])];

    private Component Item(SiteLink link)
    {
        var on = string.Equals(link.Address, Current, StringComparison.Ordinal);
        return Li.Key(link.Address)[
            on
                ? NavLink.Href(Address(link.Address)).Aria("current", "page").Class("block rounded-md bg-muted px-2 py-1.5 text-[0.8125rem] font-medium text-foreground no-underline")[link.Name]
                : NavLink.Href(Address(link.Address)).Class("block rounded-md px-2 py-1.5 text-[0.8125rem] text-foreground/80 no-underline hover:bg-muted/60")[link.Name]];
    }
}
