namespace Rask;

/// <summary>shadcn's <c>ComboboxList</c>: the rows. Left empty, it draws the ones handed to <c>Items</c>, as many as its scroll shows.</summary>
public sealed partial class UiComboboxList : UiBlock
{
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Children is null && PickerScope.Of("ComboboxList") is var (picker, view, _) ? picker.Rows(view) : children;
}
