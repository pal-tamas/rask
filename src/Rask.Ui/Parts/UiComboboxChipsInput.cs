namespace Rask;

/// <summary>shadcn's <c>ComboboxChipsInput</c>: what a combobox of several answers is typed into.</summary>
public sealed partial class UiComboboxChipsInput : UiBlock
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    private new HTMLInputElement<string> Input()
    {
        var (picker, view, _) = PickerScope.Of("ComboboxChipsInput");
        return Markup.Input.Value(string.Empty).Role("combobox").Id(picker.Ask.ControlId).Type(InputType.Text).Autocomplete("off").Disabled(picker.Ask.Locked)
            .Placeholder(view.Picked.Count > 0 ? null : Placeholder ?? picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose..."))
            .Aria(Pairs.With(picker.Names(null), ("autocomplete", "list"))).Attributes(picker.HearingMarks());
    }
}
