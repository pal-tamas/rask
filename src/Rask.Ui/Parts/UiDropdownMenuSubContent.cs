namespace Rask;

/// <summary>shadcn's <c>DropdownMenuSubContent</c>: the menu beside the row.</summary>
public sealed partial class UiDropdownMenuSubContent : UiMenuSubContent
{
    private protected override string PanelSlot => "dropdown-menu-sub-content";

    private protected override string PanelLook => UiLook.DropdownMenuContent + " " + UiLook.DropdownMenuSubContent;
}
