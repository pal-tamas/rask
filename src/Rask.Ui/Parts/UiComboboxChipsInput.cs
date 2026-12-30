namespace Rask;

/// <summary>shadcn's <c>ComboboxChipsInput</c>: what a combobox of several answers is typed into.</summary>
public sealed partial class UiComboboxChipsInput : Component
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("ComboboxChipsInput");
        return Input.Value(string.Empty).Id(picker.Ask.ControlId).Type(InputType.Text).Class(UiLook.ComboboxChipInput, Class).Role("combobox").Autocomplete("off").Disabled(picker.Ask.Locked)
            .Placeholder(view.Picked.Count > 0 ? null : Placeholder ?? picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose..."))
            .Aria(Pairs.With(picker.Names(null), ("autocomplete", "list"))).Data("slot", "combobox-chip-input").Attributes(picker.HearingMarks());
    }
}
