namespace Rask;

/// <summary>shadcn's <c>DropdownMenuCheckboxItem</c>: a row that is on or off. The menu stays open.</summary>
public sealed partial class UiDropdownMenuCheckboxItem : UiMenuCheckboxItem
{
    private protected override string Slot => "dropdown-menu-checkbox-item";

    private protected override string? Look => UiLook.DropdownMenuCheckboxItem;

    private protected override string Indicator => "dropdown-menu-checkbox-item-indicator";

    private protected override string IndicatorLook => UiLook.DropdownMenuItemIndicator;
}
