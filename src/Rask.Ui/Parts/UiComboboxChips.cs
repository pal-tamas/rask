namespace Rask;

/// <summary>shadcn's <c>ComboboxChips</c>: the box of a combobox of several answers, a chip for each and the input among them.</summary>
public sealed partial class UiComboboxChips : UiBlock
{
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Children is null ? [Ui.ComboboxValue, Ui.ComboboxChipsInput] : children;
}
