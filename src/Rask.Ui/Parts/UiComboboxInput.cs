namespace Rask;

/// <summary>shadcn's <c>ComboboxInput</c>: the field the reader types into, with the button that opens the list. Inside a <c>Ui.ComboboxContent</c> it searches the open list.</summary>
public sealed partial class UiComboboxInput : Component
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether the button that opens the list is drawn. It is, outside the list.</summary>
    public bool? ShowTrigger { get; set; }

    /// <summary>Whether what is chosen can be cleared with a button. Unset, it can where the member may be left empty.</summary>
    public bool? ShowClear { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Classes for the box.</summary>
    public string? Class { get; set; }

    /// <summary>The input's <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>The input's <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = PickerScope.Of("ComboboxInput");
        var (picker, view) = (scope.Picker, scope.View);
        var off = picker.Ask.Locked || Disabled == true;
        var clears = !scope.Inside && !off && view.Picked.Count > 0 && (ShowClear ?? picker.Ask.Clears);
        var box = Div.Class(UiLook.InputGroup, UiLook.ComboboxInput, Class).Role("group").Data(Pairs.Of(("slot", "input-group"), Pairs.When(off, "disabled", "true")));
        if (!scope.Inside)
        {
            box = box.Style("anchor-name:--" + picker.ListId);
        }

        // What is typed is the reader's: outside the list the input says the answer, inside it nothing.
        var input = Input.Value(scope.Inside ? string.Empty : view.Says ?? string.Empty).Id(scope.Inside ? picker.ListId + "-search" : picker.Ask.ControlId).Type(InputType.Text)
            .Class(UiLook.Input, UiLook.InputGroupInput).Role("combobox").Autocomplete("off").Disabled(off).Autofocus(scope.Inside)
            .Placeholder(Placeholder ?? (scope.Inside ? RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search...") : picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...")))
            .Aria(scope.Inside
                ? Pairs.With(Aria, ("controls", picker.ListId), ("expanded", "true"), ("autocomplete", "list"), ("label", RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search...")))
                : Pairs.With(picker.Names(Aria), ("autocomplete", "list")))
            .Data(Pairs.With(Data, ("slot", "input-group-control"), Pairs.When(scope.Inside, "rask-contain-keys", "Enter ArrowUp ArrowDown Home End PageUp PageDown")))
            .Attributes(picker.HearingMarks());

        return box[
            input,
            Div.Key("end").Class(UiLook.InputGroupAddon, "ui-input-group-addon-align-inline-end").Data(("slot", "input-group-addon"), ("align", "inline-end"))[
                (ShowTrigger ?? !scope.Inside) && !clears
                    ? Ui.Button.Key("open").Ghost.IconXs.Class(UiLook.InputGroupButton).Data("slot", "input-group-button").TabIndex(-1).Disabled(off).Attributes(("popovertarget", picker.PanelId))
                        .Aria("hidden", "true")[Lucide.ChevronDown.Class(UiLook.ComboboxTriggerIcon)]
                    : null,
                clears
                    ? Ui.Button.Key("clear").Ghost.IconXs.Class(UiLook.InputGroupButton, UiLook.ComboboxClear).TabIndex(-1)
                        .Aria("label", RaskStrings.Get(RaskString.SelectClear, "Clear selected")).Data(("slot", "combobox-clear"), ("rask-list-clear", "")).OnClick(picker.Clear)[Lucide.X.Class(UiLook.ComboboxClearIcon)]
                    : null
            ],
            Fragment[Children ?? []]
        ];
    }
}
