namespace Rask.Site.Frame;

/// <summary>Where the bar leads: the documentation, the components, the source, and light or dark.</summary>
public sealed partial class SiteTabs : Component
{
    /// <summary>The part of the site the page belongs to, by its address: <see cref="SiteAddress.Docs" />. Unset, none.</summary>
    public string? Current { get; set; }

    /// <summary>The link to one of the site's addresses: <see cref="SiteAddress.Link" />, which the browser loads, or the route of the app it is a page of, which changes the page in place.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("flex items-center gap-0.5")[
            Nav.Class("flex items-center gap-0.5").Aria("label", "Site")[
                Tab("Docs", SiteAddress.Docs, "docs-tab"),
                Tab("Components", SiteAddress.Components, "ui-tab max-sm:hidden"),
                Tab("Blocks", SiteAddress.Blocks, "blocks-tab max-sm:hidden"),
                Ui.Button.Ghost.Href(SiteIdentity.Repository)["GitHub"]],
            ThemeButton];

    private Component Tab(string name, string address, string hook)
    {
        var tab = Ui.Button.Ghost.Class(hook).Href(Address(address));
        return string.Equals(Current, address, StringComparison.Ordinal) ? tab.Aria("current", "page").Class(hook, "bg-muted")[name] : tab[name];
    }
}
