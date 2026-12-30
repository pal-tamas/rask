namespace Rask;

/// <summary>shadcn's <c>DropdownMenuRadioItem</c>: one of the group's rows.</summary>
public sealed partial class UiDropdownMenuRadioItem : UiMenuRadioItem
{
    private protected override string Slot => "dropdown-menu-radio-item";

    private protected override string? Look => UiLook.DropdownMenuRadioItem;

    private protected override string Indicator => "dropdown-menu-radio-item-indicator";

    private protected override string IndicatorLook => UiLook.DropdownMenuItemIndicator;
}
