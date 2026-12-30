namespace Rask;

/// <summary>shadcn's <c>ContextMenuSubContent</c>: the menu beside the row.</summary>
public sealed partial class UiContextMenuSubContent : UiMenuSubContent
{
    private protected override string PanelSlot => "context-menu-sub-content";

    private protected override string PanelLook => UiLook.ContextMenuContent + " " + UiLook.ContextMenuSubcontent;
}
