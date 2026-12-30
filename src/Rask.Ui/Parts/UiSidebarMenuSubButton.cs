namespace Rask;

/// <summary>shadcn's <c>SidebarMenuSubButton</c>: a row of a menu beneath a row.</summary>
public sealed partial class UiSidebarMenuSubButton : UiSidebarRow
{
    /// <summary>How large its words are.</summary>
    public Ui.SidebarMenuSubButtonSize? Size { get; set; }

    private protected override string PressSlot => "sidebar-menu-sub-button";

    private protected override string Part => "menu-sub-button";

    private protected override string SizeName => Size == Ui.SidebarMenuSubButtonSize.Sm ? "sm" : "md";

    private protected override string? Look => UiLook.SidebarMenuSubButton;
}
