namespace Rask;

/// <summary>shadcn's <c>ComboboxEmpty</c>: what the list says when nothing matches.</summary>
public sealed partial class UiComboboxEmpty : UiBlock
{
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children)
    {
        if (PickerScope.Of("ComboboxEmpty").Picker.AwaitsFirstAnswer)
        {
            return [RaskStrings.Get(RaskString.SelectLoading, "Loading...")];
        }

        return Children is null ? [RaskStrings.Get(RaskString.SelectEmpty, "No results found")] : children;
    }
}
