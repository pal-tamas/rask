namespace Rask;

/// <summary>shadcn's <c>ComboboxChip</c>: one answer of several, with the cross that takes it off. Backspace in the empty input takes the last one off.</summary>
public sealed partial class UiComboboxChip : UiBlock
{
    /// <summary>The answer it is; the words written inside when unset.</summary>
    public object? Value { get; set; }

    // The chip nothing is written in: what the browser draws an answer with until the page has drawn it.
    private bool Draft { get; set; }

    internal static UiComboboxChip Blank(UiComboboxChip chip)
    {
        chip.Draft = true;
        BuilderRuntime.MarkChanged(chip);
        return chip;
    }

    private HTMLDivElement Chip(HTMLDivElement chip) => Draft ? chip.Data("rask-list-chip", "") : chip;

    private UiButton ChipRemove(UiButton cross)
    {
        var (picker, words) = (PickerScope.Of("ComboboxChip").Picker, UiPickItem.WordsIn(Children));
        cross = cross.TabIndex(-1).Disabled(picker.Ask.Locked).Data("rask-list-remove", "");
        return Draft ? cross : cross.Aria("label", RaskStrings.Get(RaskString.ComboboxChipRemove, "Remove {0}", words)).OnClick(picker.Removing(Value ?? words));
    }
}
