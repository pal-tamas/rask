namespace Rask;

/// <summary>shadcn's <c>ComboboxChips</c>: the box of a combobox of several answers, a chip for each and the input among them.</summary>
public sealed partial class UiComboboxChips : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var picker = PickerScope.Of("ComboboxChips").Picker;
        return Div.Id(Id).TabIndex(-1).Class(UiLook.ComboboxChips, Class).Style("anchor-name:--" + picker.ListId + (Style is null ? "" : ";" + Style))
            .Data(Pairs.With(Data, ("slot", "combobox-chips"), ("rask-list-chips", ""), Pairs.When(picker.Ask.Locked, "disabled", "")))
            .Aria(Pairs.With(Aria, ("haspopup", "listbox"), ("expanded", "false")))[
            Children ?? [Ui.ComboboxValue, Ui.ComboboxChipsInput]
        ];
    }
}
