namespace Rask;

/// <summary>shadcn's <c>DropdownMenuSubTrigger</c>: the row that opens a menu beside it.</summary>
public sealed partial class UiDropdownMenuSubTrigger : UiMenuSubTrigger
{
    private protected override string Slot => "dropdown-menu-sub-trigger";

    private protected override string? Look => UiLook.DropdownMenuSubTrigger;

    private protected override string ArrowLook => UiLook.DropdownMenuSubTriggerIconPlaceholder;
}
