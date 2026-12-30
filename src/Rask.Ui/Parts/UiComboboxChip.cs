namespace Rask;

/// <summary>shadcn's <c>ComboboxChip</c>: one answer of several, with the cross that takes it off. Backspace in the empty input takes the last one off.</summary>
public sealed partial class UiComboboxChip : Component
{
    /// <summary>The answer it is; the words written inside when unset.</summary>
    public object? Value { get; set; }

    /// <summary>Whether its cross is drawn. It is.</summary>
    public bool? ShowRemove { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var picker = PickerScope.Of("ComboboxChip").Picker;
        var words = UiPickItem.WordsIn(Children);
        return Div.Class(UiLook.ComboboxChip, Class).Data("slot", "combobox-chip")[
            Fragment[Children ?? []],
            ShowRemove == false
                ? null
                : Ui.Button.Ghost.IconXs.Drawn("combobox-chip-remove", UiLook.ComboboxChipRemove).TabIndex(-1).Disabled(picker.Ask.Locked)
                    .Aria("label", RaskStrings.Get(RaskString.ComboboxChipRemove, "Remove {0}", words))
                    .Data("rask-list-remove", "").OnClick(picker.Removing(Value ?? words))[Lucide.X.Class(UiLook.ComboboxChipIndicatorIcon)]
        ];
    }
}
