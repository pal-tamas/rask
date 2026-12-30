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
        return Drawn(Class, Children, ShowRemove == false
            ? null
            : Cross(picker).Aria("label", RaskStrings.Get(RaskString.ComboboxChipRemove, "Remove {0}", words)).OnClick(picker.Removing(Value ?? words)));
    }

    /// <summary>A chip nothing is written in: what the browser draws an answer with until the page has drawn it.</summary>
    internal static HTMLDivElement Blank(Picker picker) => Drawn(null, null, Cross(picker));

    private static HTMLDivElement Drawn(string? own, IEnumerable<Component?>? words, Component? cross) =>
        (HTMLDivElement)Markup.Div.Class(UiLook.ComboboxChip, own).Data("slot", "combobox-chip")[Markup.Fragment[words ?? []], cross];

    private static UiButton Cross(Picker picker) =>
        (UiButton)Kit.Part(Ui.Button.Ghost.IconXs, "combobox-chip-remove", UiLook.ComboboxChipRemove).TabIndex(-1).Disabled(picker.Ask.Locked).Data(("slot", "combobox-chip-remove"), ("rask-list-remove", ""))[Lucide.X.Class(UiLook.ComboboxChipIndicatorIcon)];
}
