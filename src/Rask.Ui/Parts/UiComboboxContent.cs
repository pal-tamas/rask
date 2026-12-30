namespace Rask;

/// <summary>shadcn's <c>ComboboxContent</c>: what opens under the field. The words for no match and the list are drawn where they aren't written.</summary>
public sealed partial class UiComboboxContent : UiPickContent
{
    private protected override string Part => "ComboboxContent";

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = PickerScope.Of(Part);
        Component?[] written = [.. Children ?? []];
        var popup = Popup(scope, "combobox-content", UiLook.ComboboxContent, 6, Pairs.When(scope.Picker.Ask.Many, "chips", "true"), Pairs.When(scope.View.Rows.Count == 0, "empty", ""));
        return PopupScope.Aside(popup[Context.Provide(scope with { Inside = true })[
            scope.Picker.HasButton && !written.Any(static c => c is UiComboboxInput) ? Ui.ComboboxInput : null,
            written.Any(static c => c is UiComboboxEmpty) ? null : Ui.ComboboxEmpty,
            Fragment[written],
            written.Any(static c => c is UiComboboxList) ? null : Ui.ComboboxList]]);
    }
}
