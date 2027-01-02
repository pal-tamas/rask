using System.Diagnostics.CodeAnalysis;
using Rask.Core.Components;

namespace Rask.Site.Kit;

/// <summary>What the app's two tables share: a <c>Ui.Table</c> drawn from columns that say their heading and their cells in one place.</summary>
public abstract partial class DataTableBase<TRow> : Component, IDataTable
{
    private readonly HashSet<string> _hidden = [];
    private readonly HashSet<object> _unfolded = [];
    private Func<DataTableColumns<TRow>, IEnumerable<DataTableColumn<TRow>>> _columns = static _ => [];
    private DataTableColumn<TRow>[] _all = [];

    /// <summary>What stands over the table: a search, <c>DataTableViewOptions</c>, a button.</summary>
    public Component? Toolbar { get; set; }

    /// <summary>What it says without a row.</summary>
    public Component? Empty { get; set; }

    /// <summary>Its columns: <c>[t => [t.Column(p => p.Name), t.Actions(p => […])]]</c>.</summary>
    public Component this[Func<DataTableColumns<TRow>, IEnumerable<DataTableColumn<TRow>>> columns]
    {
        get
        {
            _columns = columns;
            return this;
        }
    }

    public IReadOnlyList<(string Key, string Name, bool Shown)> Columns => [.. _all.Where(c => c.Name is not null).Select(c => (c.Key, c.Name!, !_hidden.Contains(c.Key)))];

    public int? Chosen => Array.Find(_all, c => c.IsChosen is not null)?.IsChosen is { } isChosen ? Countable.Count(isChosen) : null;

    public abstract int Page { get; }

    public abstract int Pages { get; }

    public abstract int PageSize { get; }

    public abstract int Total { get; }

    public abstract bool IsSizable { get; }

    /// <summary>The rows of this page, null while they are on their way.</summary>
    protected abstract IReadOnlyList<TRow>? Rows { get; }

    /// <summary>The rows whose choice is counted: all there are at hand.</summary>
    protected abstract IEnumerable<TRow> Countable { get; }

    protected abstract Component? NoRow { get; }

    /// <summary>What unfolds under a row; none does while it is null.</summary>
    private protected Func<TRow, Component?>? Under { get; set; }

    protected override bool BypassRenderCache => true;

    public abstract void Resize(int size);

    public virtual string? PageKey => null;

    public virtual void Turn(int page)
    {
    }

    public void Show(string column, bool shown) => _ = shown ? _hidden.Remove(column) : _hidden.Add(column);

    protected DataTableColumn<TRow>? Find(string? key) => Array.Find(_all, c => c.Key == key);

    /// <summary>Which way <paramref name="column" /> is sorted; null when the rows are sorted by another one.</summary>
    protected abstract SortDirection? Sorted(DataTableColumn<TRow> column);

    protected abstract void Sort(DataTableColumn<TRow> column);

    protected override Component? Render()
    {
        _all = [.. _columns(new DataTableColumns<TRow>())];
        DataTableColumn<TRow>[] columns = [.. Under is null ? [] : new[] { Unfolding() }, .. _all.Where(c => !_hidden.Contains(c.Key))];
        var rows = Rows;
        return Context.Provide<IDataTable>(this)[
            Toolbar is null ? null : Div.Key("toolbar").Class("flex flex-wrap items-center gap-2 py-4")[Toolbar],
            Div.Key("table").Class("overflow-hidden rounded-md border").Aria("busy", rows is null ? "true" : "false")[
                Ui.Table[
                    Ui.TableHeader[Ui.TableRow[columns.Select(c => Heading(c, rows ?? []))]],
                    Ui.TableBody[rows switch
                    {
                        null => Enumerable.Range(0, Math.Min(PageSize, 10)).Select(i => Ui.TableRow.Key("wait-" + i)[
                            columns.Select(c => Ui.TableCell.Key(c.Key).Class(c.Classes)[Ui.Skeleton.Class("h-4 w-full")])]),
                        [] => [Ui.TableRow.Key("empty")[Ui.TableCell.ColSpan(columns.Length).Class("h-24 text-center")[NoRow]]],
                        _ => rows.SelectMany((row, i) => Drawn(row, IdOf(row) ?? i, columns)),
                    }]
                ]
            ],
            rows is null or [] || Pages == 0 ? null : DataTablePagination.Key("pages")
        ];
    }

    // What tells a row apart from the others, on this page and the next.
    [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = "A row whose Id nothing reads is told apart by itself.")]
    private static object? IdOf(TRow row) => typeof(TRow).GetProperty("Id")?.GetValue(row);

    private Component Heading(DataTableColumn<TRow> column, IReadOnlyList<TRow> rows)
    {
        var way = column.IsSortable ? Sorted(column) : null;
        var head = Ui.TableHead.Key(column.Key).Class(column.Classes);
        return column.IsSortable
            ? head.Aria("sort", way switch { SortDirection.Ascending => "ascending", SortDirection.Descending => "descending", _ => "none" })[
                Ui.Button.Ghost.Sm.Class("-mx-2.5").OnClick(() => Sort(column))[
                    column.Heading, way switch { SortDirection.Ascending => Lucide.ArrowUp, SortDirection.Descending => Lucide.ArrowDown, _ => Lucide.ChevronsUpDown }]]
            : head[column.HeadingOver?.Invoke(rows) ?? column.Heading];
    }

    private IEnumerable<Component> Drawn(TRow row, object key, DataTableColumn<TRow>[] columns)
    {
        yield return Ui.TableRow.Key(key).Data("state", _all.Any(c => c.IsChosen?.Invoke(row) == true) ? "selected" : null)[
            columns.Select(c => Ui.TableCell.Key(c.Key).Class(c.Classes)[c.Cells(row)])];
        if (Under is not null && _unfolded.Contains(IdOf(row) ?? row!))
        {
            yield return Ui.TableRow.Key("under-" + key).Id(UnderId(row))[Ui.TableCell.ColSpan(columns.Length).Class("whitespace-normal")[Under(row)]];
        }
    }

    private DataTableColumn<TRow> Unfolding() => new("#unfold", null, row =>
    {
        var key = IdOf(row) ?? row!;
        var isOpen = _unfolded.Contains(key);
        return Ui.Button.Ghost.IconXs.Aria(("label", DataTableWords.Unfold), ("expanded", isOpen ? "true" : "false"), ("controls", isOpen ? UnderId(row) : null))
            .OnClick(() => _ = isOpen ? _unfolded.Remove(key) : _unfolded.Add(key))[isOpen ? Lucide.ChevronDown : Lucide.ChevronRight];
    })
    { Classes = "w-0" };

    private static string UnderId(TRow row) => "under-" + (IdOf(row) ?? row!.GetHashCode());
}
