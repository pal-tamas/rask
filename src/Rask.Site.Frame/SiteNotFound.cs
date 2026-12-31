namespace Rask.Site.Frame;

/// <summary>What stands where no page is: the address that was asked for, and the two ways on.</summary>
public sealed partial class SiteNotFound : Component
{
    /// <summary>The address.</summary>
    public required string Path { get; set; }

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public Func<string, RouteUrl>? Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Empty.Class("min-h-[60svh]")[
            Ui.EmptyHeader[
                Ui.EmptyMedia.Icon[Lucide.Search],
                H1.Class("text-lg font-medium tracking-tight text-foreground")["Page not found"],
                Ui.EmptyDescription["There is no page at ", Code.Class("font-mono text-[0.8125rem] text-foreground [overflow-wrap:anywhere]")[Path], "."]],
            Ui.EmptyContent.Class("flex-row justify-center")[
                Ui.Button.Href(Address?.Invoke(SiteAddress.Docs) ?? SiteAddress.Link(SiteAddress.Docs))["Go to the docs"],
                Ui.Button.Outline.Href(SiteAddress.Link(SiteAddress.Home))["Home page"]]];
}
