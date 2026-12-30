namespace Rask;

/// <summary>shadcn's <c>MenubarRadioItem</c>: one of the group's rows.</summary>
public sealed partial class UiMenubarRadioItem : UiMenuRadioItem
{
    private protected override string Slot => "menubar-radio-item";

    private protected override string? Look => UiLook.MenubarRadioItem;

    private protected override string Indicator => "menubar-radio-item-indicator";

    private protected override string IndicatorLook => UiLook.MenubarRadioItemIndicator;
}
