namespace Rask.Site.Frame;

/// <summary>What stands at the foot of a page.</summary>
public sealed partial class SiteFoot : Component
{
    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Footer.Class("mx-auto flex w-full max-w-[80rem] flex-wrap items-center gap-x-1 px-4 pt-4 pb-[calc(2.5rem_+_env(safe-area-inset-bottom))] text-sm text-muted-foreground lg:px-6")[
            Span.Class("mr-auto")["Rask is free, MIT licensed."],
            Ui.Button.Link.Sm.Href(Address(SiteAddress.Components))["Components"],
            Ui.Button.Link.Sm.Href(SiteIdentity.Repository)["Source"],
            Ui.Button.Link.Sm.Class("max-sm:hidden").Href("/llms.txt")["llms.txt"]];
}
