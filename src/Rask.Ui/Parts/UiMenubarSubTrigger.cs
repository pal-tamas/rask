namespace Rask;

/// <summary>shadcn's <c>MenubarSubTrigger</c>: the row that opens a menu beside it.</summary>
public sealed partial class UiMenubarSubTrigger : UiMenuSubTrigger
{
    private protected override string Slot => "menubar-sub-trigger";

    private protected override string? Look => UiLook.DropdownMenuSubTrigger + " " + UiLook.MenubarSubTrigger;

    private protected override string ArrowLook => UiLook.DropdownMenuSubTriggerIconPlaceholder;
}
