namespace Rask.Site.Kit;

/// <summary>The kit's pages, with the place their toasts stand. The menu is the site's (<see cref="Rask.Site.Frame.SiteMenu" />).</summary>
public sealed partial class KitFrame : Component
{
    protected override Component? Render() => Div.Class("flex min-w-0 flex-1")[Children ?? [], Ui.Toaster];
}
