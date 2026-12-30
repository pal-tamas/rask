namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Sidebar</c>: the panel at the side of the page, a sheet over it on a phone.</para>
/// </remarks>
public sealed partial class UiSidebar : UiBlock
{
    /// <summary>The side of the page it stands on; the left when unset.</summary>
    public Ui.SidebarSide? Side { get; set; }

    /// <summary>How it stands beside the page: against its edge, <c>Floating</c> over it, or <c>Inset</c>, where the page is the card.</summary>
    public Ui.SidebarVariant? Variant { get; set; }

    /// <summary>What closing it leaves: nothing when unset, its icons with <c>Icon</c>. <c>None</c> can't be closed.</summary>
    public Ui.SidebarCollapsible? Collapsible { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (Collapsible == Ui.SidebarCollapsible.None)
        {
            return Box("sidebar", UiLook.Sidebar)[Children ?? []];
        }

        var open = SidebarScope.Here?.Open != false;
        var side = Side == Ui.SidebarSide.Right ? "right" : "left";
        var leaves = Collapsible == Ui.SidebarCollapsible.Icon ? "icon" : "offcanvas";
        var apart = Variant is not null;
        return Div.Class(UiLook.SidebarFrame).Data(
            ("slot", "sidebar"), ("state", open ? "expanded" : "collapsed"), ("collapsible", open ? "" : leaves), ("collapses", leaves), ("side", side),
            ("variant", Variant switch { Ui.SidebarVariant.Floating => "floating", Ui.SidebarVariant.Inset => "inset", _ => "sidebar" }))[
            Div.Class(UiLook.SidebarGap, apart ? UiLook.SidebarGapWhen : UiLook.SidebarGapElse).Data("slot", "sidebar-gap"),
            // On a phone the runtime shows the same box over the page: a popover there, and what it is to a screen reader is said then.
            Box("sidebar-container", UiLook.SidebarContainer + " " + (apart ? UiLook.SidebarContainerWhen : UiLook.SidebarContainerElse),
                ("side", side), ("sidebar-name", RaskStrings.Get(RaskString.SidebarName, "Sidebar"))).Popover(Rask.Core.Popover.Auto)[
                Div.Class(UiLook.SidebarInner).Data(("sidebar", "sidebar"), ("slot", "sidebar-inner"))[Children ?? []]
            ]
        ];
    }
}
