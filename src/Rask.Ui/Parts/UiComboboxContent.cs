namespace Rask;

/// <summary>shadcn's <c>ComboboxContent</c>: what opens under the field. The words for no match and the list are drawn where they aren't written.</summary>
public sealed partial class UiComboboxContent : UiPickContent
{
    private static Component Inside(IEnumerable<Component?> children)
    {
        var scope = PickerScope.Of("ComboboxContent");
        Component?[] written = [.. children];
        return Context.Provide(scope with { Inside = true })[
            scope.Picker.HasButton && !written.Any(static c => c is UiComboboxInput) ? Ui.ComboboxInput.ShowTrigger(false) : null,
            written.Any(static c => c is UiComboboxEmpty) ? null : Ui.ComboboxEmpty,
            Markup.Fragment[written],
            written.Any(static c => c is UiComboboxList) ? null : Ui.ComboboxList];
    }
}
