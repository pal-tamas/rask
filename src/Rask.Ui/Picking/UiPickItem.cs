namespace Rask;

/// <summary>One row, and the tick of a chosen one. What is written in it is what is drawn; <c>Text</c> is what it is found by when that is more than words.</summary>
public abstract partial class UiPickItem : UiBlock
{
    // The row it is, where the list draws the rows it was handed.
    internal int? At { get; set; }

    // A chosen row of nothing: the browser takes its tick for a pick the page has not answered yet.
    private bool Draft { get; set; }

    internal static T Blank<T>(T item)
        where T : UiPickItem
    {
        item.Draft = true;
        BuilderRuntime.MarkChanged(item);
        return item;
    }


    /// <summary>What the member holds once this is chosen; the words written inside when unset.</summary>
    public object? Value { get; set; }

    /// <summary>Whether choosing it chooses nothing: the first item of a select that may be left empty.</summary>
    public bool? None { get; set; }

    /// <summary>The words it is found and named by, when it draws more than words.</summary>
    public string? Text { get; set; }

    /// <summary>Whether it is shown and can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>The items among <paramref name="parts" />, however deep they are written.</summary>
    internal static IEnumerable<UiPickItem> In(IEnumerable<Component?>? parts)
    {
        foreach (var part in parts ?? [])
        {
            if (part is UiPickItem item)
            {
                yield return item;
            }
            else if (part?.Children is { } inside)
            {
                foreach (var deeper in In(inside))
                {
                    yield return deeper;
                }
            }
        }
    }

    internal PickRow AsRow()
    {
        var words = Text ?? WordsIn(Children).Trim();
        return new PickRow(None == true ? null : Value ?? words, words, null, Disabled == true, this);
    }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    // A list the browser keeps the pick of has the tick in every row, and the kit's sheet shows the chosen one's (parts.css).
    private protected bool ShowsItemIndicator => Draft || Here() is var (picker, view, row) && (picker.Ask.Own || view.IsPicked(row));

    private protected HTMLSpanElement ItemIndicator(HTMLSpanElement tick) => Draft ? tick.Aria("hidden", "true").Data("rask-list-tick", "") : tick.Aria("hidden", "true");

    private protected HTMLDivElement Item(HTMLDivElement item)
    {
        if (Draft)
        {
            return item;
        }

        var (picker, view, row) = Here();
        return picker.Item(item, view, At!.Value, row);
    }

    private protected IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Draft || Children is not null ? children : Here().Row.Faces;

    private (Picker Picker, PickerView View, PickRow Row) Here()
    {
        var (picker, view, _) = PickerScope.Of(GetType().Name[2..]);
        At ??= view.Rows.Index().Where(row => ReferenceEquals(row.Item.Written, this)).Select(static row => (int?)row.Index).FirstOrDefault()
            ?? throw new InvalidOperationException($"Ui.{GetType().Name[2..]} is drawn by a component of its own, where its list can't see it, or beside .Items(…), which draws the rows itself: write it straight in the list.");
        return (picker, view, view.Rows[At.Value]);
    }

    // The text written inside, whatever is around it.
    internal static string WordsIn(IEnumerable<Component?>? children) =>
        string.Join(' ', (children ?? []).Select(static child => child is Rask.Core.Components.Text text ? text.Value : WordsIn(child?.Children)).Where(static words => !string.IsNullOrWhiteSpace(words)));
}
