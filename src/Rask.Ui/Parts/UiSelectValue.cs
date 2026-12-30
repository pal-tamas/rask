namespace Rask;

/// <summary>shadcn's <c>SelectValue</c>: the words of what is chosen, or what is written in it.</summary>
public sealed partial class UiSelectValue : UiBlock
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    private string Words
    {
        get
        {
            var (picker, view, _) = PickerScope.Of("SelectValue");
            return view.Says ?? Placeholder ?? picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...");
        }
    }

    // Marked, so the browser can say a pick in it before the page has.
    private HTMLSpanElement Value(HTMLSpanElement value) => Children is null && !PickerScope.Of("SelectValue").Picker.Ask.Many ? value.Data("rask-list-words", Words) : value;

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Children is null ? [Words] : children;
}
