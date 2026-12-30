using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask;

/// <summary>A data table over a query's page of rows: the database sorts and pages, and the page's address keeps both.</summary>
/// <typeparam name="TRow">A row.</typeparam>
[RaskChainEntry("UiDataTable")]
public sealed partial class UiPagedDataTable<TRow> : DataTableBase<TRow>
{
    private TableKey? _sortKey, _wayKey, _pageKey, _sizeKey;
    private Enum? _sort;
    private SortDirection _way;
    private int _plainSize;
    private Component? _nothingYet, _noMatch;

    /// <summary>The page of rows, as the page of the app reads it.</summary>
    public required Query<RowPage<TRow>> Of { get; set; }

    private protected override IEnumerable<TRow> Counted => Of.Data?.Rows ?? [];

    /// <inheritdoc cref="UiDataTable{TRow}.Toolbar(Component[])" />
    public UiPagedDataTable<TRow> Toolbar(params Component?[] parts)
    {
        Over(parts);
        return this;
    }

    /// <summary>Sorts by the page's own query parameters: each sortable column names its member of the enum, and the query orders by the same two.</summary>
    /// <typeparam name="TSort">The page's enum of columns.</typeparam>
    /// <param name="sort">The page's column property: <c>Sort</c>.</param>
    /// <param name="direction">The page's direction property: <c>Dir</c>.</param>
    /// <param name="sortMember">Filled by the compiler.</param>
    /// <param name="directionMember">Filled by the compiler.</param>
    /// <returns>This table.</returns>
    public UiPagedDataTable<TRow> SortIn<TSort>(
        TSort sort, SortDirection direction, [CallerArgumentExpression(nameof(sort))] string sortMember = "", [CallerArgumentExpression(nameof(direction))] string directionMember = "")
        where TSort : struct, Enum
    {
        (_sort, _way) = (sort, direction);
        (_sortKey, _wayKey) = (TableKey.Of(sortMember, nameof(SortIn)), TableKey.Of(directionMember, nameof(SortIn)));
        return this;
    }

    /// <summary>Keeps the page of the list in the page's own query parameter: a link for each step, and the first page is said by leaving it out.</summary>
    /// <param name="page">The page's own property: <c>Page</c>.</param>
    /// <param name="pageMember">Filled by the compiler.</param>
    /// <returns>This table.</returns>
    public UiPagedDataTable<TRow> PageIn(int? page, [CallerArgumentExpression(nameof(page))] string pageMember = "")
    {
        _pageKey = TableKey.Of(pageMember, nameof(PageIn));
        return this;
    }

    /// <summary>The same, with how many rows a page shows, which the reader chooses.</summary>
    /// <param name="page">The page's own property: <c>Page</c>.</param>
    /// <param name="size">The page's own property, which starts with the size nobody chose: <c>Size</c>.</param>
    /// <param name="pageMember">Filled by the compiler.</param>
    /// <param name="sizeMember">Filled by the compiler.</param>
    /// <returns>This table.</returns>
    public UiPagedDataTable<TRow> PageIn(int? page, int size, [CallerArgumentExpression(nameof(page))] string pageMember = "", [CallerArgumentExpression(nameof(size))] string sizeMember = "")
    {
        _sizeKey = TableKey.Of(sizeMember, nameof(PageIn));
        _plainSize = _sizeKey.Initial as int? ?? size;
        return PageIn(page, pageMember);
    }

    /// <summary>What it says without a row: while there is none yet, and while what narrows the list leaves none.</summary>
    /// <param name="nothingYet">The words for a list with nothing in it.</param>
    /// <param name="noMatch">The words for one the address narrows; the others when left out.</param>
    /// <returns>This table.</returns>
    public UiPagedDataTable<TRow> Empty(Component? nothingYet, Component? noMatch = null)
    {
        (_nothingYet, _noMatch) = (nothingYet, noMatch);
        return this;
    }

    private static RouteState? Route => LiveRenderContext.Current?.Services?.GetService<RouteState>();

    private protected override Component? EmptyWords(IReadOnlyList<DataTableColumn<TRow>> columns) =>
        (IsNarrowed() ? _noMatch : null) ?? _nothingYet ?? RaskStrings.Get(RaskString.TableEmpty, "No results.");

    // Every key of the address but the list's own and Rask's narrows it: a search, a tab, a filter.
    private bool IsNarrowed() => Route?.Query.Any(said => !StringValues.IsNullOrEmpty(said.Value) && !said.Key.StartsWith("rask-", StringComparison.OrdinalIgnoreCase)
        && !new[] { _sortKey, _wayKey, _pageKey, _sizeKey }.Any(own => string.Equals(own?.Key, said.Key, StringComparison.OrdinalIgnoreCase))) == true;

    private protected override IReadOnlyList<TRow>? Shown(IReadOnlyList<DataTableColumn<TRow>> columns) => Of.Data?.Rows;

    private static Enum Column(DataTableColumn<TRow> column) => column.SortsBy ?? throw new InvalidOperationException(
        $"The rows are sorted by the database, so the column \"{column.Key}\" names what by: .Sortable(ParcelSort.Name), with SortIn(Sort, Dir) on the table.");

    private protected override SortDirection? Sorted(DataTableColumn<TRow> column) => Equals(Column(column), _sort) ? _way : null;

    private protected override Task Sort(DataTableColumn<TRow> column)
    {
        if (_sortKey is null || _wayKey is null)
        {
            throw new InvalidOperationException("A column is sortable and the table does not say where the order is kept: Ui.DataTable.Of(Rows).SortIn(Sort, Dir).");
        }

        var route = Navigator.RequireCurrent().Route;
        var by = Column(column);
        var turned = Equals(_sortKey.Read(route, by), by) && Equals(_wayKey.Read(route, _way), SortDirection.Ascending) ? SortDirection.Descending : SortDirection.Ascending;
        Rask.Core.Go.With([_sortKey.Says(by), _wayKey.Says(turned), .. FirstPage()]);
        return Task.CompletedTask;
    }

    private KeyValuePair<string, string?>[] FirstPage() => _pageKey is { } key ? [new(key.Key, null)] : [];

    private protected override DataTableScope Scope(IReadOnlyList<(string Key, string Name, bool Shown)> columns, Func<string, bool, Task> show, int? chosen)
    {
        // The page the rows are of: one asked for past the end is the last there is, and the steps go on from there.
        var (page, size, total) = Of.Data is { } read ? (read.Number, read.Size, read.Total) : (1, 10, 0);
        return new DataTableScope(columns, show, page, _pageKey is null ? 0 : Math.Max(1, (int)(((long)total + size - 1) / size)), size, total, chosen, Address, static _ => Task.CompletedTask,
            _sizeKey is null ? null : Resize);
    }

    private RouteUrl Address(int page)
    {
        var said = _pageKey!.Says(page, 1);
        return Route?.With(said.Key, said.Value) ?? new RouteUrl("?" + said.Key + "=" + said.Value);
    }

    private Task Resize(int size)
    {
        Rask.Core.Go.With([_sizeKey!.Says(size, _plainSize), .. FirstPage()]);
        return Task.CompletedTask;
    }
}
