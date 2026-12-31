namespace Rask;

/// <summary>shadcn's <c>ComboboxClear</c>: the button that takes off what is chosen, there while something is.</summary>
public sealed partial class UiComboboxClear : UiBlock
{
    /// <summary>Whether it can't be pressed.</summary>
    public bool? Disabled { get; set; }

    private static bool ShowsClear => PickerScope.Of("ComboboxClear").View.Picked.Count > 0;

    private UiInputGroupButton Clear(UiInputGroupButton button)
    {
        var picker = PickerScope.Of("ComboboxClear").Picker;
        return button.TabIndex(-1).Disabled(Disabled == true || picker.Ask.Locked).Aria("label", RaskStrings.Get(RaskString.SelectClear, "Clear selected")).Data("rask-list-clear", "").OnClick(picker.Clear);
    }
}
