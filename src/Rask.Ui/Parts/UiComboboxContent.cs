namespace Rask;

/// <summary>shadcn's <c>ComboboxContent</c>: what opens under the field. Left empty, it is the words for no match and the list, under an input where a button opens it.</summary>
public sealed partial class UiComboboxContent : UiPickContent
{
    private Component Inside(IEnumerable<Component?> children)
    {
        var scope = PickerScope.Of("ComboboxContent");
        return Context.Provide(scope with { Inside = true })[Children is null ? Whole(scope.Picker.HasButton) : children];
    }

    private static Component?[] Whole(bool hasButton) =>
    [
        hasButton ? Ui.ComboboxInput.ShowTrigger(false).Placeholder(RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search...")) : null,
        Ui.ComboboxEmpty[RaskStrings.Get(RaskString.SelectEmpty, "No results found")],
        Ui.ComboboxList,
    ];
}
