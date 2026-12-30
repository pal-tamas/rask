namespace Rask;

/// <summary>shadcn's <c>MenubarCheckboxItem</c>: a row that is on or off. The menu stays open.</summary>
public sealed partial class UiMenubarCheckboxItem : UiMenuCheckboxItem
{
    private protected override string Slot => "menubar-checkbox-item";

    private protected override string? Look => UiLook.MenubarCheckboxItem;

    private protected override string Indicator => "menubar-checkbox-item-indicator";

    private protected override string IndicatorLook => UiLook.MenubarCheckboxItemIndicator;
}
