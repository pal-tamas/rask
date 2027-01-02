namespace Rask.Site.Frame;

/// <summary>"On This Page": the links to a page's sections.</summary>
public sealed partial class DocSections : Component
{
    /// <summary>The sections.</summary>
    public required IReadOnlyList<SiteHeading> Headings { get; set; }

    /// <summary>The page's own address, as <see cref="Link" /> takes it.</summary>
    public required string Address { get; set; }

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Link { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Headings.Count == 0 ? null : Nav.Aria("label", "On This Page")[
            P.Class("mb-2 text-xs text-muted-foreground")["On This Page"],
            Ul.Class("flex flex-col")[Headings.Select(heading => Li.Key(heading.Id).Class(heading.Level == 3 ? "pl-4" : null)[
                NavLink.Href($"{Link(Address)}#{heading.Id}").Class("block py-1 text-[0.8125rem] text-muted-foreground no-underline transition-colors hover:text-foreground")[heading.Text]])]];
}
