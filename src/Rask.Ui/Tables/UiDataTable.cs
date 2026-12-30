namespace Rask;

/// <summary>shadcn's data table: a <c>Ui.Table</c> whose columns say their heading and their cells in one place, with sorting, columns to hide, rows to choose and pages.</summary>
/// <remarks>
///     <para>
///         Of rows at hand it sorts and pages by itself. Of a query's page, <c>Query&lt;RowPage&lt;T&gt;&gt;</c>, the database does: say the
///         page's own query parameters with <c>SortIn(Sort, Dir)</c> and <c>PageIn(Page)</c>, and every press moves the address.
///     </para>
///     <para>What the rows are narrowed by is the page's: <c>.Of(payments.Where(p => p.Email.Contains(_typed)))</c>.</para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// record Payment(string Id, string Email, decimal Amount);
///
/// Payment[] payments = [new("a1", "ken@example.com", 316), new("b2", "abe@example.com", 242)];
///
/// Ui.DataTable.Of(payments)[t => [
///     t.Column(p => p.Email).Sortable(),
///     t.Column(p => p.Amount),
///     t.Actions(p => [Ui.DropdownMenuItem["View payment"]])
/// ]]
///     ]]></code>
/// </example>
/// <typeparam name="TRow">A row.</typeparam>
public sealed partial class UiDataTable<TRow> : DataTableBase<TRow>
{
    private const int Plain = 10;

    private string? _by;
    private bool _down;
    private int _page = 1;
    private int? _size;
    private Component? _empty;

    /// <summary>The rows, all of them.</summary>
    public required IEnumerable<TRow> Of { get; set; }

    /// <summary>How many rows a page shows; ten when unset.</summary>
    public int? PageSize { get; set; }

    private TRow[] Rows => [.. Of];

    private int Size => Math.Max(1, _size ?? PageSize ?? Plain);

    private protected override IEnumerable<TRow> Counted => Rows;

    /// <summary>What stands over the table: a search, <c>Ui.DataTableViewOptions</c>, a button.</summary>
    /// <param name="parts">The parts, from the start.</param>
    /// <returns>This table.</returns>
    public UiDataTable<TRow> Toolbar(params Component?[] parts)
    {
        Over(parts);
        return this;
    }

    /// <summary>What it says without a row.</summary>
    /// <param name="words">The words.</param>
    /// <returns>This table.</returns>
    public UiDataTable<TRow> Empty(Component? words)
    {
        _empty = words;
        return this;
    }

    private protected override Component? EmptyWords(IReadOnlyList<DataTableColumn<TRow>> columns) => _empty ?? RaskStrings.Get(RaskString.TableEmpty, "No results.");

    private protected override IReadOnlyList<TRow> Shown(IReadOnlyList<DataTableColumn<TRow>> columns)
    {
        IEnumerable<TRow> rows = Rows;
        if (columns.FirstOrDefault(column => string.Equals(column.Key, _by, StringComparison.Ordinal)) is { } by)
        {
            rows = _down ? rows.OrderDescending(new Values(by)) : rows.Order(new Values(by));
        }

        return [.. rows.Skip((At(Rows.Length) - 1) * Size).Take(Size)];
    }

    // A page past the end, of rows that became fewer, is the last one there is.
    private int At(int total) => Math.Clamp(_page, 1, Pages(total));

    private int Pages(int total) => Math.Max(1, (total + Size - 1) / Size);

    private protected override SortDirection? Sorted(DataTableColumn<TRow> column)
    {
        if (!column.HasValue)
        {
            throw new InvalidOperationException($"The column \"{column.Key}\" is drawn, so there is nothing to sort it by. Give it a member: t.Column(p => p.Name).Cell(p => …).Sortable().");
        }

        if (!string.Equals(column.Key, _by, StringComparison.Ordinal))
        {
            return null;
        }

        return _down ? SortDirection.Descending : SortDirection.Ascending;
    }

    private protected override Task Sort(DataTableColumn<TRow> column)
    {
        (_down, _by) = (Sorted(column) == SortDirection.Ascending, column.Key);
        return Task.CompletedTask;
    }

    private protected override DataTableScope Scope(IReadOnlyList<(string Key, string Name, bool Shown)> columns, Func<string, bool, Task> show, int? chosen)
    {
        var total = Rows.Length;
        return new DataTableScope(columns, show, At(total), Pages(total), Size, total, chosen, null, Turn, Resize);
    }

    private Task Turn(int page)
    {
        _page = page;
        return Task.CompletedTask;
    }

    private Task Resize(int size)
    {
        (_size, _page) = (size, 1);
        return Task.CompletedTask;
    }

    private sealed class Values(DataTableColumn<TRow> by) : IComparer<TRow>
    {
        public int Compare(TRow? x, TRow? y) => (by.ValueOf(x!), by.ValueOf(y!)) switch
        {
            (string a, string b) => TextOrder.Current.Compare(a, b),
            var (a, b) => Comparer<object>.Default.Compare(a, b),
        };
    }
}
