namespace Rask;

internal sealed partial class Picker
{
    /// <summary>The rows, for a list no item was written in.</summary>
    internal IEnumerable<Component?> Rows(PickerView view)
    {
        if (view.Window is not { } window)
        {
            return Enumerable.Range(0, view.Rows.Count).Select(at => Row(view, at));
        }

        var drawn = Math.Max(window.Start, Math.Min(window.End, view.Rows.Count));
        return
        [
            Unseen("before", window.Start),
            .. Enumerable.Range(window.Start, drawn - window.Start).Select(at => Row(view, at)),
            Unseen("after", Counted(view) - drawn),
        ];
    }

    // The room of rows not drawn: a scroll faster than the page draws the rows it lands on shows rows on their way, not a gap.
    private HTMLDivElement Unseen(string key, int rows) =>
        Div.Key("ui:" + key).Style(string.Create(CultureInfo.InvariantCulture, $"height:calc({rows} * {RowHeight}){(_tall ? $";background-size:calc(60% - 0.375rem) {LeastRow}px" : "")}")).Class("ui-list-unseen").Aria("hidden", "true");

    // One of the rows it was handed, as shadcn's item.
    private Component Row(PickerView view, int at)
    {
        var row = view.Rows[at];
        return Ask.Select ? At(Ui.SelectItem.Key(row.Value ?? "ui:none")) : At(Ui.ComboboxItem.Key(row.Value ?? "ui:none"));

        T At<T>(T item)
            where T : UiPickItem
        {
            item.At = at;
            BuilderRuntime.MarkChanged(item);
            return item;
        }
    }

    /// <summary>What a row does, drawn or not in a window of many: a press picks it, the browser finds it by its words.</summary>
    internal HTMLDivElement Item(HTMLDivElement item, PickerView view, int at, PickRow row)
    {
        var picked = view.IsPicked(row);
        item = item.Key(row.Value ?? "ui:none").Id(ListId + "-" + at.ToString(CultureInfo.InvariantCulture))
            .Aria(Pairs.Of(
                ("selected", picked ? "true" : "false"), Pairs.When(row.Off, "disabled", "true"),
                Pairs.When(_windowed, "posinset", (at + 1).ToString(CultureInfo.InvariantCulture)),
                Pairs.When(_windowed, "setsize", Counted(view).ToString(CultureInfo.InvariantCulture))))
            .Data(Pairs.Of(
                ("rask-list-text", row.Text), Pairs.When(row.Detail is not null, "rask-list-keywords", row.Detail),
                Pairs.When(picked, "selected", ""), Pairs.When(row.Off, "disabled", ""), Pairs.When(Ask.Own, "rask-list-value", Posted(row.Value))));
        if (_windowed)
        {
            item = item.Style(_tall ? $"height:calc{RowHeight}" : "height:var(--list-row-height)").Title(row.Title);
        }

        return row.Off || Ask.Own ? item : item.OnClick(Picking(row.Value));
    }
}
