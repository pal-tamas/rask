namespace Rask;

/// <summary>shadcn's <c>MenubarSubContent</c>: the menu beside the row.</summary>
public sealed partial class UiMenubarSubContent : UiMenuSubContent
{
    private protected override string PanelSlot => "menubar-sub-content";

    private protected override string PanelLook => UiLook.DropdownMenuContent + " " + UiLook.DropdownMenuSubContent + " " + UiLook.MenubarSubContent;
}
