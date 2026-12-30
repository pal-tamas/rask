namespace Rask;

/// <summary>shadcn's <c>ContextMenuRadioItem</c>: one of the group's rows.</summary>
public sealed partial class UiContextMenuRadioItem : UiMenuRadioItem
{
    private protected override string Slot => "context-menu-radio-item";

    private protected override string? Look => UiLook.ContextMenuRadioItem;

    private protected override string Indicator => "context-menu-radio-item-indicator";

    private protected override string IndicatorLook => UiLook.ContextMenuItemIndicator;
}
