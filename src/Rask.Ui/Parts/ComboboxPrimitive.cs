namespace Rask;

/// <summary>Base UI's <c>Combobox</c>, the pieces that keep nothing of their own: each asks the list it stands in (<see cref="Picker" />).</summary>
internal static class ComboboxPrimitive
{
    internal static HTMLDivElement List(HTMLDivElement list)
    {
        var (picker, view, _) = PickerScope.Of("ComboboxList");
        list = list.Id(picker.ListId).TabIndex(-1).Data(Pairs.Of(picker.WindowMarks(view)))
            .Aria(Pairs.Of(
                Pairs.When(FieldScope.For(picker.Ask.ControlId) is not null, "labelledby", picker.Ask.ControlId + "-label"), Pairs.When(picker.Ask.Many, "multiselectable", "true")));
        return picker.Windowed ? list.OnScroll(picker.Scrolled) : list;
    }

    internal static HTMLDivElement Empty(HTMLDivElement words)
    {
        var (picker, view, _) = PickerScope.Of("ComboboxEmpty");
        return words.Data(Pairs.Of(
            ("rask-list-empty", ""), Pairs.When(view.Rows.Count > 0, "hidden", ""), Pairs.When(picker.Asks, "rask-list-loading", RaskStrings.Get(RaskString.SelectLoading, "Loading..."))));
    }

    internal static HTMLDivElement Chips(HTMLDivElement chips)
    {
        var picker = PickerScope.Of("ComboboxChips").Picker;
        return chips.TabIndex(-1).Style("anchor-name:--" + picker.ListId).Data(Pairs.Of(("rask-list-chips", ""), Pairs.When(picker.Ask.Locked, "disabled", "")))
            .Aria(("haspopup", "listbox"), ("expanded", "false"));
    }

    internal static UiInputGroupButton Clear(UiInputGroupButton button) => button.TabIndex(-1)
        .Aria("label", RaskStrings.Get(RaskString.SelectClear, "Clear selected")).Data("rask-list-clear", "").OnClick(PickerScope.Of("ComboboxClear").Picker.Clear);
}
