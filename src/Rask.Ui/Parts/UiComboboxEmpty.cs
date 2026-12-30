namespace Rask;

/// <summary>shadcn's <c>ComboboxEmpty</c>: what the list says when nothing matches.</summary>
public sealed partial class UiComboboxEmpty : UiBlock
{
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => (PickerScope.Of("ComboboxEmpty").Picker.AwaitsFirstAnswer, Children) switch
    {
        (true, _) => [RaskStrings.Get(RaskString.SelectLoading, "Loading...")],
        (_, null) => [RaskStrings.Get(RaskString.SelectEmpty, "No results found")],
        _ => children,
    };
}
