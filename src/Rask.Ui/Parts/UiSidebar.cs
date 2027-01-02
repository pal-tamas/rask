namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Sidebar</c>: the panel at the side of the page, a sheet over it on a phone.</para>
/// </remarks>
public sealed partial class UiSidebar : UiBlock
{
    private static string State => SidebarScope.Here?.Open == false ? "collapsed" : "expanded";

    // On a phone the runtime shows the same box over the page: a popover there, and what it is to a screen reader is said then.
    private HTMLDivElement Root(HTMLDivElement box) =>
        box.Popover(Rask.Core.Popover.Auto).Data(Pairs.Of(("collapses", Collapsible is Ui.SidebarCollapsible.Icon ? "icon" : "offcanvas"), ("sidebar-name", RaskStrings.Get(RaskString.SidebarName, "Sidebar"))));
}
