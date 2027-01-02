namespace Rask.Old;

// Ui.Pillbox: the same list under a trigger that shows every picked option as a pill. What differs from the
// select is here — the trigger, the pills, the input among them. What the keys and the pointer do is the
// browser's (rask-hooks/list.ts), as recorded on Flux's page: Space opens it, a letter typed on the closed trigger
// switches the next option that starts with it, Backspace in the empty input takes the last pill off, and a
// pick empties what was typed.
public abstract partial class UiSelectControl<T>
{
    /// <summary>The pillbox this control is the list of, when it is one's.</summary>
    internal UiPillboxFace? Pills { get; private set; }

    private bool PillsCombobox => Pills?.Combobox == true;

    /// <summary>Makes this control a pillbox's. The kit's own chain step, for <c>Ui.Pillbox</c>.</summary>
    /// <param name="face">What the pillbox draws that the select does not.</param>
    internal UiSelectControl<T> AsPillbox(UiPillboxFace face)
    {
        Pills = face;
        // What a generated step does when it writes a new value: the control is drawn again with it.
        BuilderRuntime.MarkChanged(this);

        return this;
    }

    private Component PillTrigger(View view)
    {
        var slot = Pills!.Trigger;
        var off = IsOff(view.Parts);
        // With nothing to type into, the trigger is the combobox; otherwise it is the button over one.
        var plain = !Searches;
        var pills = view.Answers;
        var trigger = Div
            .Key(TriggerKey)
            .TabIndex(PillsCombobox || off ? -1 : 0)
            .Role(plain ? "combobox" : "button")
            .Class(UiPillboxLook.Trigger, UiPillboxLook.TriggerSize(IsSmall(slot)), PillsCombobox ? UiPillboxLook.TriggerWithInput : UiPillboxLook.TriggerPressed, slot?.Class)
            .Aria(PillTriggerAria(view, plain))
            .Attributes(PillTriggerMarks(view, view.Field.Invalid || slot?.Invalid == true || view.Parts.Input?.Invalid == true, off, plain));
        if (!PillsCombobox)
        {
            trigger = trigger.Id(view.Field.ControlId);
        }

        // Keyed, all three: the clear button comes and goes between the pills and the chevron.
        return trigger[
            Div.Key("picked").Class(UiPillboxLook.Selected)[
                PillsCombobox ? null : Box(UiPillboxLook.Contents, "rask-list-blank", PillPlaceholder(pills.Length, slot?.Placeholder ?? Placeholding)),
                Div.Class(UiPillboxLook.Pills)[
                    Box(UiPillboxLook.Contents, "rask-list-pills",
                        pills.Length > 0 ? Div.Class(UiPillboxLook.Contents)[pills.Select(answer => Pill(answer, off))] : null),
                    PillsCombobox ? PillInput(view, pills.Length, off) : null
                ]
            ],
            InputClear(view),
            PillsCombobox
                ? Button.Key("chevron").Type(ButtonType.Button).TabIndex(-1).Class(UiPillboxLook.InputChevron).Data("ui-button", "")[
                    Ui.Icon.Name(Ui.IconName.ChevronUpDown).Mini.Class(UiPillboxLook.InputChevronIcon)
                ]
                : Ui.Icon.Key("chevron").Name(Ui.IconName.ChevronDown).Mini.Class(UiPillboxLook.Chevron, UiPillboxLook.ChevronSize(IsSmall(slot)))
        ];
    }

    private bool IsSmall(UiPillboxTrigger? slot) =>
        slot?.Size is { } size ? size == Ui.PillboxSize.Sm : Height == Ui.SelectSize.Sm;

    private static Component? PillPlaceholder(int pills, string? placeholder) =>
        pills == 0 && placeholder is not null
            ? Span.Class(UiPillboxLook.Placeholder).Data("ui-pillbox-placeholder", "")[placeholder]
            : null;

    // One pill for each answer that has a face (Remember), in the order they were picked, as Flux shows them —
    // not the order the options are written in, and whether or not the option is among the rows now.
    // Held, its cross is the browser's (rask-hooks/lib/list-held.ts).
    private Component Pill(Answer answer, bool off)
    {
        var value = answer.Value;

        return PillOf(answer.Face.FormValue, answer.Face.SelectedText, off, Held ? null : () => RemoveAsync(value));
    }

    // A pill: of the answer that posts `value`, or the blank one the browser fills (no value). `remove` is the
    // page's own press on the cross; none where the browser takes the pill off.
    private Component PillOf(string? value, string words, bool off, Func<Task>? remove)
    {
        var small = IsSmall(Pills!.Trigger);
        var cross = Div.Class(UiPillboxLook.Remove, UiPillboxLook.RemoveSize(small));
        if (!off)
        {
            cross = remove is null
                ? cross.Attributes(UiPillboxLook.RemoveMarks)
                : cross.Attributes(UiDraws.With(UiPillboxLook.RemoveMarks, ("click", CommitDraws))).OnClick(remove);
        }

        var pill = Div.Class(UiPillboxLook.Pill, UiPillboxLook.PillSize(small));

        // The option's words, never its content: Flux's pill is text, whatever the row draws beside it.
        // Backspace in the empty input presses the last cross (`data-rask-list-remove`, rask-hooks/list.ts).
        return (value is null ? pill.Data("rask-list-pill", "") : pill.Key(value).Data("value", value))[
            Div.Class(UiPillboxLook.PillWords)[words],
            cross[Ui.Icon.Name(Ui.IconName.XMark).Micro]
        ];
    }

    private HTMLInputElement<string> PillInput(View view, int pills, bool off)
    {
        var slot = view.Parts.Input;
        var placeholder = slot?.Placeholder ?? Placeholding;
        var aria = new Dictionary<string, string?>(view.Field.Aria, StringComparer.Ordinal)
        {
            ["autocomplete"] = "list",
            ["controls"] = ListId,
        };
        var marks = HearingMarks(UiPillboxLook.InputMarks(placeholder), view.Parts.Create is not null);

        return Input
            // Only what the page itself holds: what is typed is the reader's, and a render says nothing of it.
            .Value(slot?.Value ?? string.Empty)
            .Id(view.Field.ControlId)
            .Type(InputType.Text)
            // The placeholder is the pillbox's while it holds nothing; Flux keeps it beside the pills as data.
            .Placeholder(pills == 0 ? placeholder : string.Empty)
            .Role("combobox")
            .Disabled(off)
            .Class(UiPillboxLook.Input, slot?.Class)
            .Aria(aria)
            .Attributes(marks);
    }

    private Dictionary<string, string?> PillTriggerAria(View view, bool plain)
    {
        // The input is the field's control where there is one; the trigger is, everywhere else.
        var aria = PillsCombobox
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            : new Dictionary<string, string?>(view.Field.Aria, StringComparer.Ordinal);
        if (plain)
        {
            aria["controls"] = ListId;
            aria["autocomplete"] = "none";
        }

        aria["haspopup"] = "listbox";
        aria["expanded"] = "false";

        return aria;
    }

    private Dictionary<string, string?> PillTriggerMarks(View view, bool invalid, bool off, bool plain)
    {
        var marks = TriggerMarks(view, "data-ui-pillbox-trigger", invalid, anchors: false);
        marks["style"] = "anchor-name:--" + Prefixed;
        // Flux's trigger opens on these and the page behind it does not move; as a button over a search field it
        // lets Enter through.
        marks["data-rask-contain-keys"] = plain ? "Enter Space ArrowUp ArrowDown" : "Space ArrowUp ArrowDown";
        if (off)
        {
            marks["data-disabled"] = null;
        }

        return marks;
    }

    private string? PillPopupLook() => (Pills, HasSearchField) switch
    {
        (null, _) => null,
        (_, true) => UiPillboxLook.SearchedPopup,
        _ => UiPillboxLook.Popup,
    };

    private string? PillListLook() => Pills is null ? null : UiPillboxLook.SearchedList;

    // A row of a windowed list keeps every line it draws to one: nothing in it can make it taller than the window counts.
    private Component?[] RowContent(UiSelectOption option, bool oneLine) =>
        Pills is null
            ? [UiListboxRow.Content(option, checkbox: Indicator == Ui.SelectIndicator.Checkbox, oneLine: oneLine)]
            : UiPillboxRow.Content(option, oneLine);
}
