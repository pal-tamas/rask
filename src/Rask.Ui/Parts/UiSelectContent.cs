namespace Rask;

/// <summary>shadcn's <c>SelectContent</c>: the list. Left empty, it draws the rows the select was handed.</summary>
public sealed partial class UiSelectContent : UiPickContent
{
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children)
    {
        var (picker, view, _) = PickerScope.Of("SelectContent");
        return Children is null ? [Ui.SelectGroup[picker.Rows(view)]] : children;
    }
}
