using System.Text;

namespace Rask;

/// <summary>
/// One heading of a <see cref="UiTable" />: Flux's <c>flux:table.column</c>. It is the <c>&lt;th&gt;</c>.
/// </summary>
/// <remarks>
/// A sortable heading draws its label as a button with a chevron beside it — after the label, or before
/// it when the heading is aligned to the end, so the label stays by that edge. The table does not sort
/// anything: the page keeps which column is sorted and which way, says so with <see cref="Sorted" /> and
/// <see cref="Direction" />, and reorders its rows when <see cref="OnSort" /> fires.
/// </remarks>
public sealed partial class UiTableColumn : UiElement, IUiHost
{
    // Flux's heading, less what every heading shares: its box, size, weight, ink and the line under it are the kit
    // sheet's, once (ui.css, `[data-ui-column]`). A heading writes what differs: the group its alignment names, the
    // sortable group with the sort button's own margin taken back where it ends the heading, and the sticky edge.
    private const string SortGroup = "group/sortable";

    // A utility, as Flux writes it, not a sheet rule: it outweighs the sort button's own `-me-2`, which is a utility too.
    private const string SortEdge = "**:data-ui-table-sortable:last:me-0";

    // The label and the sort button follow the heading's alignment group, so neither has a list per alignment.
    private const string Label = @"flex in-[.group\/center-align]:justify-center in-[.group\/end-align]:justify-end";

    // An end-aligned heading draws its chevron before the label, hung into the space on that side, and ends its words
    // where its numbers end (TA, 2026-11-10): SortEdge keeps the button inside the heading, so it gives up its end
    // padding instead. Flux's docs show no sortable column at the end to measure.
    private const string SortButton = "flex items-center gap-1 -my-1 -ms-2 -me-2 px-2 py-1 "
        + "[text-align:inherit] [text-indent:inherit] [text-shadow:inherit] [text-transform:inherit] [word-spacing:inherit] "
        + @"in-[.group\/end-align]:flex-row-reverse in-[.group\/end-align]:pe-0 in-[.group\/end-align]:-ms-8";

    private const string SortIcon = "rounded-sm text-zinc-400 group-hover/sortable:text-zinc-800 dark:group-hover/sortable:text-white";

    private const string SortHint = "opacity-0 group-hover/sortable:opacity-100";

    private const int Aligns = (int)Ui.Align.End + 1;

    // Every list a heading can write, built once: by width (none first), alignment, sortability and stickiness. Null
    // where there is nothing to write.
    private static readonly string?[] Lists = [.. new Ui.ColumnWidth?[] { null }.Concat(Enum.GetValues<Ui.ColumnWidth>().Cast<Ui.ColumnWidth?>())
        .SelectMany(width => Enum.GetValues<Ui.Align>().SelectMany(align =>
            new[] { false, true }.SelectMany(sortable => new[] { false, true }.Select(sticky =>
                UiTableBox.Join(Group(align), sortable ? SortGroup : "", sticky ? UiTableBox.Stuck : "", sortable ? SortEdge : "",
                    width is { } w ? UiColumnWidths.Class(w) : "")))))];

    private static readonly UiPartMarker Marker = new("ui-column");

    // A sortable heading waits on its own sort like a button: the runtime marks the cell that carries the
    // click, and the table dims its rows by that mark (ui.css).
    private static readonly UiPartMarker Waiting = Marker.And("rask-loading");

    /// <summary>
    ///     Where the heading sits in its column. Start unless this says otherwise — or, for a <see cref="Width" /> of
    ///     numbers or of the row's actions, the end.
    /// </summary>
    public Ui.Align? Align { get; set; }

    /// <summary>
    ///     How wide the column is, by what it holds: <c>Ui.TableColumn.Width(Ui.ColumnWidth.Day)</c>. A table whose headings
    ///     name widths fills its box, is never narrower than they take together, and keeps every column where it is while
    ///     its rows change; a long label wraps.
    /// </summary>
    /// <remarks>
    ///     Not Flux's: an addition the owner approved (2026-11-04). A column left without one takes what the others
    ///     leave, as <see cref="Ui.ColumnWidth.Rest" /> does. The heading of
    ///     <see cref="Ui.ColumnWidth.Actions" />, <see cref="Ui.ColumnWidth.Buttons" /> or <see cref="Ui.ColumnWidth.RowMenu" /> given no words says "Actions" to a
    ///     screen reader; <see cref="Ui.ColumnWidth.RowMenu" /> is sticky, as the row's ⋯ cells under it are. On paper the widths give
    ///     way. The cells under it still say their own alignment: <c>Ui.TableCell.End</c> under a number.
    /// </remarks>
    public Ui.ColumnWidth? Width { get; set; }

    /// <summary>Makes the heading a button that asks for this column to be sorted.</summary>
    public bool? Sortable { get; set; }

    /// <summary>Whether the rows are sorted by this column now: its chevron stays visible.</summary>
    public bool? Sorted { get; set; }

    /// <summary>Which way the sorted column runs. Ascending unless this says otherwise.</summary>
    public SortDirection? Direction { get; set; }

    /// <summary>
    ///     The member of the list's sort enum this heading sorts by, set by
    ///     <see cref="UiTableColumnSorting.Sortable{TSort}(UiTableColumn, TSort)" />.
    /// </summary>
    internal Enum? SortsBy { get; set; }

    /// <summary>Keeps the column in view while the others scroll sideways under it.</summary>
    /// <remarks>
    ///     Give it a background — <c>.Class("bg-white dark:bg-zinc-900")</c> — and make the
    ///     <see cref="UiTableCell" />s under it sticky too.
    /// </remarks>
    public bool? Sticky { get; set; }

    /// <summary>Fired when a sortable heading is clicked, or its button is activated from the keyboard.</summary>
    /// <remarks>
    ///     It is the heading cell's click, which is where Flux's <c>wire:click</c> lands; a column that
    ///     also sets <c>OnClick</c> runs that first.
    /// </remarks>
    public Callback OnSort { get; set; }

    /// <inheritdoc />
    /// <remarks>None: it renders the <c>&lt;th&gt;</c> with its label wrapped inside.</remarks>
    protected override string? TagName => null;

    /// <inheritdoc />
    /// <remarks>What this heading writes beyond the shared look, then the call site's class, which wins over that look.</remarks>
    protected override string? ResolveClass() =>
        UiTableBox.WithClass(Lists[(((Width is { } width ? (int)width + 1 : 0) * Aligns) + (int)(Align ?? Implied)) * 4 + (Sortable is true ? 2 : 0) + (Sticks ? 1 : 0)], Class);

    /// <summary>Whether the column stays in view while the others scroll under it: told so, or a row menu's.</summary>
    internal bool Sticks => Sticky is true || UiColumnWidths.Sticks(Width);

    // The edge the width's values keep to, where the call site names none: else the member's, the end for a number.
    private Ui.Align Implied => Width is { } width ? UiColumnWidths.Align(width) : _member?.Align ?? default;

    private protected override IReadOnlyDictionary<string, string?> ResolveData() =>
        (Sortable is true ? Waiting : Marker).With(Data);

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (_member is { Listed: false })
        {
            return null;
        }

        var label = Div.Class(Label);

        return HostedElement.Tag("th").Owner(this)[Sortable is true ? label[SortControl()] : label[Words ?? Unworded()]];
    }

    // What the heading says: the words in its brackets, else the name of the member it is bound to.
    private IEnumerable<Component?>? Words => Children ?? (_member is { } member ? [(Component)member.Label] : null);

    // A row actions column the page gives no words still has a name, for a screen reader alone.
    private Component?[] Unworded() =>
        Width is { } width && UiColumnWidths.HeadsActions(width)
            ? [Span.Class("sr-only")[RaskStrings.Get(RaskString.RowActionsHeading, "Actions")]]
            : [];

    /// <inheritdoc />
    /// <remarks>
    ///     The sort handler stands in for the click for the length of the walk, as the resolved ARIA does; and the
    ///     heading the rows are sorted by says which way, in <c>aria-sort</c>, unless the call site said otherwise.
    /// </remarks>
    protected override void WriteAttributes(StringBuilder sb)
    {
        var sort = AriaSort;
        var click = OnClick;
        AriaSort = sort ?? Says();
        if (Sortable is true && OnSort.HasValue)
        {
            OnClick = click.HasValue ? new Callback<PointerEvent>(e => ClickThenSort(click, e)) : OnSort;
        }

        try
        {
            base.WriteAttributes(sb);
        }
        finally
        {
            AriaSort = sort;
            OnClick = click;
        }
    }

    // What a screen reader is told of the sort (WAI-ARIA): which way the sorted column runs, and nothing on any other
    // heading — a sortable column the rows are not sorted by carries no aria-sort, not "none". Only where the heading
    // draws the sort, as its chevron is: a heading that is not sortable says nothing of it.
    private Rask.Core.AriaSort? Says()
    {
        if (Sortable is not true || Sorted is not true)
        {
            return null;
        }

        return Direction is SortDirection.Descending ? Rask.Core.AriaSort.Descending : Rask.Core.AriaSort.Ascending;
    }

    void IUiHost.WriteHostAttributes(StringBuilder sb) => WriteAttributes(sb);

    private async Task ClickThenSort(Callback<PointerEvent> click, PointerEvent e)
    {
        await click.Invoke(e).ConfigureAwait(false);
        await OnSort.Invoke().ConfigureAwait(false);
    }

    private Component SortControl() =>
        Button.Type(ButtonType.Button).Class(SortButton).Data("ui-table-sortable", "")[
            Div[Words ?? []],
            Div.Class(SortIcon)[Indicator()]
        ];

    // A sorted column shows which way it runs; any other shows, on hover, the chevron a click would bring. Keyed, so a
    // sort that moves to another column swaps the one for the other rather than sending the heading again.
    private Component Indicator() =>
        Sorted is true
            ? Chevron(down: Direction is SortDirection.Descending).Key("sorted")
            : Div.Key("hint").Class(SortHint)[Chevron(down: true)];

    private static UiIcon Chevron(bool down) =>
        Ui.Icon.Name(down ? Ui.IconName.ChevronDown : Ui.IconName.ChevronUp).Variant(Ui.IconVariant.Micro);

    private static string Group(Ui.Align align) => align switch
    {
        Ui.Align.Center => "group/center-align",
        Ui.Align.End => "group/end-align",
        _ => "",
    };
}
