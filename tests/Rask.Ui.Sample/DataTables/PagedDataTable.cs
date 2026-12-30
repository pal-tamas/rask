using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Rask.Core.Querying;

namespace Parcels;

/// <summary>The app's table over a query's page of rows: the database sorts and pages, and the page's address keeps both.</summary>
/// <remarks><c>DataTable.Of(Rows).SortIn(Sort, Dir).PageIn(Page, Size)[t => [t.Column(p => p.Email).Sortable(PaymentSort.Email)]]</c>, over the page's own query parameters.</remarks>
[RaskChainEntry("DataTable")]
public sealed partial class PagedDataTable<TRow>(RouteState route) : DataTableBase<TRow>
{
    private string? _sortKey, _wayKey, _pageKey, _sizeKey;
    private Enum? _sort;
    private SortDirection _way;

    /// <summary>The page of rows, as the page of the app reads it.</summary>
    public required Query<RowPage<TRow>> Of { get; set; }

    /// <summary>What it says while something in the address narrows the list to nothing; <c>Empty</c> when unset.</summary>
    public Component? NoMatch { get; set; }

    // The page the rows are of: one asked for past the end is the last there is, and the steps go on from there.
    public override int Page => Of.Data?.Number ?? 1;

    public override int Pages => _pageKey is null ? 0 : Math.Max(1, (Total + PageSize - 1) / PageSize);

    public override int PageSize => Of.Data?.Size ?? 10;

    public override int Total => Of.Data?.Total ?? 0;

    public override bool IsSizable => _sizeKey is not null;

    protected override IReadOnlyList<TRow>? Rows => Of.Data?.Rows;

    protected override IEnumerable<TRow> Countable => Of.Data?.Rows ?? [];

    protected override Component? NoRow => (IsNarrowed ? NoMatch : null) ?? Empty ?? DataTableWords.NoRow;

    // Every key of the address but the table's own: a search, a tab, a filter.
    private bool IsNarrowed => route.Query.Any(q => !string.IsNullOrEmpty(q.Value) && !new[] { _sortKey, _wayKey, _pageKey, _sizeKey }.Contains(q.Key, StringComparer.OrdinalIgnoreCase));

    /// <summary>Sorts by the page's own query parameters. Each sortable column names its member of the enum.</summary>
    public PagedDataTable<TRow> SortIn<TSort>(TSort sort, SortDirection direction, [CallerArgumentExpression(nameof(sort))] string sortMember = "", [CallerArgumentExpression(nameof(direction))] string wayMember = "")
        where TSort : struct, Enum
    {
        (_sort, _way, _sortKey, _wayKey) = (sort, direction, KeyOf(sortMember), KeyOf(wayMember));
        return this;
    }

    /// <summary>Keeps the page of the list in the page's own query parameter: a link for each step.</summary>
    public PagedDataTable<TRow> PageIn(int? page, [CallerArgumentExpression(nameof(page))] string pageMember = "")
    {
        _pageKey = KeyOf(pageMember);
        return this;
    }

    /// <summary>The same, with how many rows a page shows, which the reader chooses.</summary>
    public PagedDataTable<TRow> PageIn(int? page, int size, [CallerArgumentExpression(nameof(page))] string pageMember = "", [CallerArgumentExpression(nameof(size))] string sizeMember = "")
    {
        _sizeKey = KeyOf(sizeMember);
        return PageIn(page, pageMember);
    }

    public override void Resize(int size) => Go.With([KeyValuePair.Create<string, string?>(_sizeKey!, size.ToString(CultureInfo.InvariantCulture)), new(_pageKey!, null)]);

    public override Component Step(UiButton button, int page, LucideIcon icon) => button.Href(route.With(_pageKey!, page == 1 ? null : page.ToString(CultureInfo.InvariantCulture)))[icon];

    protected override SortDirection? Sorted(DataTableColumn<TRow> column) => Equals(column.SortsBy, _sort) ? _way : null;

    protected override void Sort(DataTableColumn<TRow> column)
    {
        var by = column.SortsBy ?? throw new InvalidOperationException($"The database sorts these rows, so the column {column.Key} says by what: .Sortable(PaymentSort.Email).");
        var way = Sorted(column) == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;
        var moves = new List<KeyValuePair<string, string?>> { new(_sortKey!, Said(by)), new(_wayKey!, Said(way)) };
        if (_pageKey is not null)
        {
            moves.Add(new(_pageKey, null));
        }

        Go.With([.. moves]);
    }

    // Sort → sort, as the page's [QueryParam] reads it.
    private static string KeyOf(string member) => JsonNamingPolicy.CamelCase.ConvertName(member[(member.LastIndexOf('.') + 1)..]);

    // The first of an enum is what a page starts with, and is said by leaving it out.
    private static string? Said(Enum value) => Convert.ToInt32(value, CultureInfo.InvariantCulture) == 0 ? null : JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
