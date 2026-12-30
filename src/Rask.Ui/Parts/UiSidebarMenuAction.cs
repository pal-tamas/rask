namespace Rask;

/// <summary>shadcn's <c>SidebarMenuAction</c>: a small button at the end of a row, beside the row's own. One with an icon alone needs a name: <c>.Aria("label", …)</c>.</summary>
public sealed partial class UiSidebarMenuAction : UiSidebarPress
{
    /// <summary>Whether it is seen only while the pointer or the keyboard is on its row; a phone always shows it.</summary>
    public bool? ShowOnHover { get; set; }

    private protected override string PressSlot => "sidebar-menu-action";

    private protected override string Part => "menu-action";

    private protected override string? Look => ShowOnHover == true ? UiLook.SidebarMenuAction + " " + UiLook.SidebarMenuActionWhen : UiLook.SidebarMenuAction;
}
