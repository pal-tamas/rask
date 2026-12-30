namespace Rask;

/// <summary>The list, which opens beside what is pressed or typed into. Left empty, it draws the rows it was handed.</summary>
public abstract partial class UiPickContent : UiBlock
{
    private protected static Component Portal(Component popup) => PopupScope.Aside(popup);

    // Opened and shut in the browser: the page says nothing of it, and hears nothing.
    private protected static HTMLDivElement Popup(HTMLDivElement popup, Ui.Side side, Ui.Align align, int sideOffset, int alignOffset, bool alignItemWithTrigger = false)
    {
        var (picker, view, _) = PickerScope.Of("SelectContent or ComboboxContent");
        popup = popup.Id(picker.PanelId).Popover(Rask.Core.Popover.Auto).TabIndex(-1).Class("ui-popup ui-popup-list")
            .Style(new PopupScope(picker.ListId).Hangs(side, align, sideOffset, alignOffset))
            .Data(Pairs.Of([
                ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, sideOffset, alignOffset) + (alignItemWithTrigger ? " over" : "")),
                .. picker.Ask.Select
                    ? [("rask-lock", ""), .. picker.WindowMarks(view)]
                    : new[] { Pairs.When(picker.Ask.Many, "chips", "true"), Pairs.When(view.Rows.Count == 0, "empty", "") }]));
        return picker.Ask.Select && picker.Windowed ? popup.OnScroll(picker.Scrolled) : popup;
    }

    private protected static HTMLDivElement List(HTMLDivElement list)
    {
        var picker = PickerScope.Of("SelectContent").Picker;
        return list.Id(picker.ListId).TabIndex(-1).Data("slot", "select-list").Aria(Pairs.Of(
            Pairs.When(FieldScope.For(picker.Ask.ControlId) is not null, "labelledby", picker.Ask.ControlId + "-label"), Pairs.When(picker.Ask.Many, "multiselectable", "true")));
    }
}
