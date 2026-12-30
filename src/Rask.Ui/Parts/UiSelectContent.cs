namespace Rask;

/// <summary>shadcn's <c>SelectContent</c>: the list. Left empty, it draws the rows the select was handed.</summary>
public sealed partial class UiSelectContent : UiPickContent
{
    private protected override string Part => "SelectContent";

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = PickerScope.Of(Part);
        var (picker, view, _) = scope;
        var popup = Popup(scope, "select-content", UiLook.SelectContent, 4, [("rask-lock", ""), .. picker.WindowMarks(view)]);
        var list = Div.Id(picker.ListId).Role("listbox").TabIndex(-1).Data("slot", "select-list").Aria(Pairs.Of(
            Pairs.When(FieldScope.For(picker.Ask.ControlId) is not null, "labelledby", picker.Ask.ControlId + "-label"), Pairs.When(picker.Ask.Many, "multiselectable", "true")));
        return PopupScope.Aside((picker.Windowed ? popup.OnScroll(picker.Scrolled) : popup)[list[Children ?? [Ui.SelectGroup[picker.Rows(view)]]]]);
    }
}
