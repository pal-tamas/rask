namespace Rask;

/// <summary>shadcn's <c>ComboboxItem</c>: one row, and the tick of a chosen one. What is written in it is what is drawn; <c>Text</c> is what it is found by when that is more than words.</summary>
public sealed partial class UiComboboxItem : UiPickItem
{
    private protected override string Part => "ComboboxItem";
}
