namespace Rask;

/// <summary>shadcn's <c>ComboboxEmpty</c>: what the list says when nothing matches.</summary>
public sealed partial class UiComboboxEmpty : UiBlock
{
    private static IEnumerable<Component?> Inside(IEnumerable<Component?> children) =>
        PickerScope.Of("ComboboxEmpty").Picker.AwaitsFirstAnswer ? [RaskStrings.Get(RaskString.SelectLoading, "Loading...")] : children;
}
