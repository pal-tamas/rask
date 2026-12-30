namespace Rask;

/// <summary>shadcn's <c>ComboboxGroup</c>: rows under a <c>Ui.ComboboxLabel</c>. A search that leaves none of them takes the group away.</summary>
public sealed partial class UiComboboxGroup : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render() => Box("combobox-group", UiLook.ComboboxGroup).Role("group")[Children ?? []];
}
