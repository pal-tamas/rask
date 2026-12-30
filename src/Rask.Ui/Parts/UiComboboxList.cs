namespace Rask;

/// <summary>shadcn's <c>ComboboxList</c>: the rows. Left empty, it draws the ones handed to <c>Items</c>, as many as its scroll shows.</summary>
public sealed partial class UiComboboxList : Component
{
    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("ComboboxList");
        var list = Div.Id(picker.ListId).Role("listbox").TabIndex(-1).Class(UiLook.ComboboxList, Class)
            .Aria(Pairs.Of(
                Pairs.When(FieldScope.For(picker.Ask.ControlId) is not null, "labelledby", picker.Ask.ControlId + "-label"), Pairs.When(picker.Ask.Many, "multiselectable", "true")))
            .Data(Pairs.Of([("slot", "combobox-list"), .. picker.WindowMarks(view)]));
        return (picker.Windowed ? list.OnScroll(picker.Scrolled) : list)[Children ?? picker.Rows(view)];
    }
}
