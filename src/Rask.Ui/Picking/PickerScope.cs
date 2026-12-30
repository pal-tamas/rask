namespace Rask;

/// <summary>What the parts of a combobox or a select read of the list they are of.</summary>
internal sealed record PickerScope(Picker Picker, PickerView View, bool Inside = false)
{
    internal static PickerScope Of(string part) => Context.Get<PickerScope>()
        ?? throw new InvalidOperationException($"Ui.{part} stands inside a Ui.Combobox or a Ui.Select: Ui.Combobox.Items(rows)[Ui.{part}[…]].");
}
