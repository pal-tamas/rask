namespace Rask;

/// <summary>shadcn's <c>ComboboxInput</c>: the field the reader types into, with the button that opens the list. Inside a <c>Ui.ComboboxContent</c> it searches the open list.</summary>
/// <remarks>
///     <para><b>Usage</b></para>
///     <para><c>Class</c> is the box's; every other step is the input's.</para>
/// </remarks>
public sealed partial class UiComboboxInput : UiBlock
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    // What is typed is the reader's: outside the list the input says the answer, inside it nothing.
    private new HTMLInputElement<string> Input()
    {
        var (picker, view, inside) = PickerScope.Of("ComboboxInput");
        var input = Markup.Input.Value(inside ? string.Empty : view.Says ?? string.Empty).Role("combobox").Type(InputType.Text).Autocomplete("off").Disabled(picker.Ask.Locked || Disabled == true)
            .Attributes(picker.HearingMarks());
        return inside
            ? input.Id(picker.ListId + "-search").Autofocus(true).Placeholder(Placeholder).Data("rask-contain-keys", "Enter ArrowUp ArrowDown Home End PageUp PageDown")
                .Aria(Pairs.Of(("controls", picker.ListId), ("expanded", "true"), ("autocomplete", "list"), Pairs.When(Placeholder is null, "label", RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search..."))))
            : picker.Marked(input).Id(picker.Ask.ControlId).Placeholder(Placeholder ?? picker.Waits).Style("anchor-name:--" + picker.ListId)
                .Aria(Pairs.With(picker.Names(null), ("autocomplete", "list")));
    }
}
