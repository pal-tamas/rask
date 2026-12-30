namespace Rask;

/// <summary>shadcn's <c>ComboboxInput</c>: the field the reader types into, with the button that opens the list. Inside a <c>Ui.ComboboxContent</c> it searches the open list.</summary>
/// <remarks><c>Class</c> is the box's; every other step is the input's.</remarks>
public sealed partial class UiComboboxInput : UiBlock
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    // What is typed is the reader's: outside the list the input says the answer, inside it nothing.
    private new HTMLInputElement<string> Input()
    {
        var (picker, view, inside) = PickerScope.Of("ComboboxInput");
        var search = RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search...");
        var input = Markup.Input.Value(inside ? string.Empty : view.Says ?? string.Empty).Role("combobox").Type(InputType.Text).Autocomplete("off").Disabled(picker.Ask.Locked || Disabled == true)
            .Attributes(picker.HearingMarks());
        return inside
            ? input.Id(picker.ListId + "-search").Autofocus(true).Placeholder(Placeholder ?? search).Data("rask-contain-keys", "Enter ArrowUp ArrowDown Home End PageUp PageDown")
                .Aria(Pairs.Of(("controls", picker.ListId), ("expanded", "true"), ("autocomplete", "list"), ("label", search)))
            : input.Id(picker.Ask.ControlId).Placeholder(Placeholder ?? picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...")).Style("anchor-name:--" + picker.ListId)
                .Aria(Pairs.With(picker.Names(null), ("autocomplete", "list")));
    }
}
