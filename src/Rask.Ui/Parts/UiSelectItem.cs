namespace Rask;

/// <summary>shadcn's <c>SelectItem</c>: one row, and the tick of a chosen one. <c>Ui.SelectItem.None["Any size"]</c> chooses nothing.</summary>
public sealed partial class UiSelectItem : UiPickItem
{
    private protected override string Part => "SelectItem";
}
