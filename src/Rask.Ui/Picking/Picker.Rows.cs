namespace Rask;

internal sealed partial class Picker
{
    /// <summary>The rows, for a list no item was written in.</summary>
    internal IEnumerable<Component?> Rows(PickerView view)
    {
        if (view.Window is not { } window)
        {
            return Enumerable.Range(0, view.Rows.Count).Select(at => Row(view, at, null, null));
        }

        var drawn = Math.Max(window.Start, Math.Min(window.End, view.Rows.Count));
        return
        [
            Unseen("before", window.OffsetBefore),
            .. Enumerable.Range(window.Start, drawn - window.Start).Select(at => Row(view, at, null, null)),
            Unseen("after", window.OffsetAfter + ((window.End - drawn) * ListWindow.Row)),
        ];
    }

    // The room of rows not drawn: a scroll faster than the page draws the rows it lands on shows rows on their way, not a gap.
    private static HTMLDivElement Unseen(string key, int height) =>
        Div.Key("ui:" + key).Style(string.Create(CultureInfo.InvariantCulture, $"height:{height}px")).Class("ui-list-unseen").Aria("hidden", "true");

    /// <summary>The row at <paramref name="at" />, drawn as shadcn's item: its words or <paramref name="content" />, and the tick of a chosen one.</summary>
    internal Component Row(PickerView view, int at, IEnumerable<Component?>? content, string? own)
    {
        var row = view.Rows[at];
        var picked = view.IsPicked(row);
        var (slot, look) = Ask.Select ? ("select-item", UiLook.SelectItem) : ("combobox-item", UiLook.ComboboxItem);
        Component?[] words = [.. content ?? row.Draw?.Invoke() ?? [Span.Class("ui-row")[row.Text], row.Detail is { } detail ? Span.Class("ui-row-detail")[detail] : null]];

        var item = Div.Key(row.Value ?? "ui:none").Id(ListId + "-" + at.ToString(CultureInfo.InvariantCulture)).Role("option").Class(look, own)
            .Aria(Pairs.Of(
                ("selected", picked ? "true" : "false"), Pairs.When(row.Off, "disabled", "true"),
                Pairs.When(_windowed, "posinset", (at + 1).ToString(CultureInfo.InvariantCulture)),
                Pairs.When(_windowed, "setsize", Counted(view).ToString(CultureInfo.InvariantCulture))))
            .Data(Pairs.Of(
                ("slot", slot), ("rask-list-text", row.Text), Pairs.When(row.Detail is not null, "rask-list-keywords", row.Detail),
                Pairs.When(picked, "selected", ""), Pairs.When(row.Off, "disabled", "")));
        if (_windowed)
        {
            item = item.Style(string.Create(CultureInfo.InvariantCulture, $"height:{ListWindow.Row}px")).Title(row.Title);
        }

        return (row.Off ? item : item.OnClick(Picking(row.Value)))[
            Ask.Select ? Span.Class(UiLook.SelectItemText)[words] : Fragment[words],
            picked ? Tick() : null
        ];
    }

    private HTMLSpanElement Tick() =>
        (HTMLSpanElement)Span.Class(Ask.Select ? UiLook.SelectItemIndicator : UiLook.ComboboxItemIndicator).Aria("hidden", "true")[
            Lucide.Check.Class(Ask.Select ? UiLook.SelectItemIndicatorIcon : UiLook.ComboboxItemIndicatorIcon)];
}
