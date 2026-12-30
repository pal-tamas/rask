namespace Rask;

/// <summary>What a data table of rows at hand and one of a query's page share: its columns, what stands over it, what it says when it is empty.</summary>
/// <typeparam name="TRow">A row.</typeparam>
public abstract partial class DataTableBase<TRow> : UiBlock
{
    private readonly HashSet<string> _hidden = new(StringComparer.Ordinal);
    private Func<DataTableColumns<TRow>, IEnumerable<DataTableColumn<TRow>?>> _columns = static _ => [];
    private Component?[] _toolbar = [];

    /// <summary>Its columns: <c>[t => [t.Column(p => p.Name), t.Actions(p => […])]]</c>.</summary>
    /// <param name="columns">The columns, in order; one that is null is left out.</param>
    public Component this[Func<DataTableColumns<TRow>, IEnumerable<DataTableColumn<TRow>?>> columns]
    {
        get
        {
            _columns = columns;
            return this;
        }
    }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected void Over(Component?[] parts) => _toolbar = parts;

    /// <summary>The rows to draw, null while they are on their way.</summary>
    private protected abstract IReadOnlyList<TRow>? Shown(IReadOnlyList<DataTableColumn<TRow>> columns);

    private protected abstract Component? EmptyWords(IReadOnlyList<DataTableColumn<TRow>> columns);

    /// <summary>Which way <paramref name="column" /> is sorted; null when the rows are sorted by another one.</summary>
    private protected abstract SortDirection? Sorted(DataTableColumn<TRow> column);

    private protected abstract Task Sort(DataTableColumn<TRow> column);

    private protected abstract DataTableScope Scope(IReadOnlyList<(string Key, string Name, bool Shown)> columns, Func<string, bool, Task> show, int? chosen);

    private protected abstract IEnumerable<TRow> Counted { get; }

    private Task Show(string key, bool shown)
    {
        _ = shown ? _hidden.Remove(key) : _hidden.Add(key);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        DataTableColumn<TRow>[] all = [.. _columns(new DataTableColumns<TRow>()).OfType<DataTableColumn<TRow>>()];
        DataTableColumn<TRow>[] columns = [.. all.Where(column => !_hidden.Contains(column.Key))];
        var rows = Shown(all);
        var select = Array.Find(all, static column => column.IsChosen is not null)?.IsChosen;
        var scope = Scope([.. all.Where(static c => c.Name is not null).Select(c => (c.Key, c.Name!, !_hidden.Contains(c.Key)))], Show, select is null ? null : Counted.Count(select));
        return Box("data-table", null)[Context.Provide(scope)[
            _toolbar.Length == 0 ? null : Div.Key("toolbar").Class("ui-data-table-toolbar").Data("slot", "data-table-toolbar")[_toolbar],
            Div.Key("table").Class("ui-data-table-frame").Aria(Pairs.Of(Pairs.When(rows is null, "busy", "true")))[
                Ui.Table[
                    Ui.TableHeader[Ui.TableRow[columns.Select(column => Head(column, rows ?? []))]],
                    Ui.TableBody[rows switch
                    {
                        null => Enumerable.Range(0, Math.Min(scope.Size, 10)).Select(i => Ui.TableRow.Key("wait-" + i.ToString(CultureInfo.InvariantCulture))[
                            columns.Select(column => Ui.TableCell.Key(column.Key).Class(column.Classes)[Ui.Skeleton.Class("ui-data-table-wait")])]),
                        [] => [Ui.TableRow.Key("empty")[Ui.TableCell.ColSpan(Math.Max(1, columns.Length)).Class("ui-data-table-empty")[EmptyWords(all)]]],
                        _ => rows.Select((row, i) => Ui.TableRow.Key(RowKey.Of(row, i)).Data(Pairs.Of(Pairs.When(select?.Invoke(row) == true, "state", "selected")))[
                            columns.Select(column => Ui.TableCell.Key(column.Key).Class(Classes(column))[column.Drawn(row)])]),
                    }]
                ]
            ],
            rows is not null && scope.Total > 0 && scope.Pages > 0 ? Ui.DataTablePagination.Key("pages") : null
        ]];
    }

    private static string? Classes(DataTableColumn<TRow> column) => (column.AtEnd, column.Classes) switch
    {
        (true, null) => "ui-data-table-end",
        (true, var own) => "ui-data-table-end " + own,
        _ => column.Classes,
    };

    private Component Head(DataTableColumn<TRow> column, IReadOnlyList<TRow> rows)
    {
        var way = column.IsSortable ? Sorted(column) : null;
        return Ui.TableHead.Key(column.Key).Class(Classes(column))
            .Aria(Pairs.Of(Pairs.When(column.IsSortable, "sort", way switch { SortDirection.Ascending => "ascending", SortDirection.Descending => "descending", _ => "none" })))[
            column switch
            {
                { HeadingOver: { } over } => over(rows),
                { IsSortable: true } => Ui.Button.Ghost.Sm.Class("ui-data-table-sort").OnClick(() => Sort(column))[
                    column.Heading, way switch { SortDirection.Ascending => Lucide.ArrowUp, SortDirection.Descending => Lucide.ArrowDown, _ => Lucide.ChevronsUpDown }],
                _ => column.Heading,
            }];
    }
}
