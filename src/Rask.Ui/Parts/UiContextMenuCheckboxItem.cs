namespace Rask;

/// <summary>shadcn's <c>ContextMenuCheckboxItem</c>: a row that is on or off. The menu stays open.</summary>
public sealed partial class UiContextMenuCheckboxItem : UiMenuCheckboxItem
{
    private protected override string Slot => "context-menu-checkbox-item";

    private protected override string? Look => UiLook.ContextMenuCheckboxItem;

    private protected override string Indicator => "context-menu-checkbox-item-indicator";

    private protected override string IndicatorLook => UiLook.ContextMenuItemIndicator;
}
