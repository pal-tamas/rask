namespace Rask.Site.Kit;

/// <summary>The app's table over rows at hand, which it sorts and pages by itself: <c>DataTable.Of(payments)[t => [t.Column(p => p.Email).Sortable()]]</c>.</summary>
public sealed partial class DataTable<TRow> : DataTableBase<TRow>
{
    private string? _by;
    private bool _isDown;
    private int _page = 1;
    private int _size = 10;

    /// <summary>The rows, all of them. What narrows them is the page's.</summary>
    public required IEnumerable<TRow> Of { get; set; }

    public override int Page => Math.Clamp(_page, 1, Pages); // rows that became fewer end sooner

    public override int Pages => Math.Max(1, (Total + _size - 1) / _size);

    public override int PageSize => _size;

    public override int Total => Of.Count();

    public override bool IsSizable => true;

    protected override IEnumerable<TRow> Countable => Of;

    protected override Component? NoRow => Empty ?? DataTableWords.NoRow;

    protected override IReadOnlyList<TRow> Rows
    {
        get
        {
            var rows = Of;
            if (Find(_by)?.Value is { } value)
            {
                var order = Comparer<object?>.Create((x, y) => (x, y) is (string a, string b) ? TextOrder.Current.Compare(a, b) : Comparer<object?>.Default.Compare(x, y));
                rows = _isDown ? rows.OrderByDescending(value, order) : rows.OrderBy(value, order);
            }

            return [.. rows.Skip((Page - 1) * _size).Take(_size)];
        }
    }

    /// <summary>What unfolds under a row, drawn once it is opened: <c>.Unfold(p => Ui.Table[…])</c>.</summary>
    public DataTable<TRow> Unfold(Func<TRow, Component?> under)
    {
        Under = under;
        return this;
    }

    public override void Resize(int size) => (_size, _page) = (size, 1);

    public override void Turn(int page) => _page = page;

    protected override SortDirection? Sorted(DataTableColumn<TRow> column) => column.Key != _by ? null : _isDown ? SortDirection.Descending : SortDirection.Ascending;

    protected override void Sort(DataTableColumn<TRow> column) => (_isDown, _by) = (Sorted(column) == SortDirection.Ascending, column.Key);
}
