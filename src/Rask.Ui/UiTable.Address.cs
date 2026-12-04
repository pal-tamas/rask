using System.Globalization;
using System.Runtime.CompilerServices;
using Rask.Core.Routing;

namespace Rask;

// A list page's table: its sort and its page kept in the page's address, the step back past its end, two empty rows.
public sealed partial class UiTable
{
    /// <summary>The <see cref="UiFilters" /> that drives this table, whose filters in force narrow the list.</summary>
    internal UiFilters? Filters { get; set; }

    /// <summary>
    ///     Sorts the list by one column the way the page's <paramref name="direction" /> says — a query parameter of the
    ///     page, <c>[QueryParam] public SortDirection Dir { get; set; }</c>: the sortable heading's press turns it round
    ///     in the address (<c>?dir=descending</c>), and the heading shows what it holds.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Not Flux's: an addition the owner approved (2026-11-04) for a list page. The list sorts by one column — the
    ///         first sortable heading, or the one the page marks <c>Sorted()</c>. The page orders its rows by its own
    ///         <c>Dir</c>: <c>Supplier.OrderBy(s =&gt; s.Name, Dir)</c>. A sort takes the list back to its first page, and
    ///         the direction the page starts with — its initializer — is named by leaving the key out.
    ///     </para>
    ///     <code>
    ///     [QueryParam] public SortDirection Dir { get; set; }
    ///
    ///     Ui.Table.Of(groups).SortIn(Dir)[
    ///         Ui.TableColumns[Ui.TableColumn.Sortable()["Name"]],
    ///         …
    ///     ]
    ///     </code>
    ///     A heading the page gives its own <c>OnSort</c> keeps it: the page answers that press itself.
    /// </remarks>
    /// <param name="direction">The page's own direction property: <c>Dir</c>.</param>
    /// <param name="directionMember">Filled by the compiler: the property's name, which says its query key.</param>
    /// <returns>This table.</returns>
    public UiTable SortIn(SortDirection direction, [CallerArgumentExpression(nameof(direction))] string directionMember = "")
    {
        var address = Address();
        address.Sorting = null;
        address.Direction = UiTableSort.Of(direction, directionMember);
        return this;
    }

    /// <summary>
    ///     Sorts the list by the column the page's <paramref name="sort" /> names, the way its
    ///     <paramref name="direction" /> says — both query parameters of the page, one enum on both sides: each sortable
    ///     heading names the member it sorts by, and the page's query orders by the same two.
    /// </summary>
    /// <remarks>
    ///     A press on another heading sorts by it, ascending; a press on the sorted one turns it round. What the page
    ///     starts with — its initializers — is named by leaving the keys out.
    ///     <code>
    ///     public enum SupplierSort { Name, Vat }
    ///
    ///     [QueryParam] public SupplierSort Sort { get; set; }
    ///     [QueryParam] public SortDirection Dir { get; set; }
    ///
    ///     Ui.Table.Of(suppliers).SortIn(Sort, Dir)[
    ///         Ui.TableColumns[
    ///             Ui.TableColumn.Sortable(SupplierSort.Name)["Name"],
    ///             Ui.TableColumn.Sortable(SupplierSort.Vat)["VAT number"]
    ///         ],
    ///         …
    ///     ]
    ///
    ///     Supplier.SortBy(Sort, Dir, (SupplierSort.Name, s =&gt; s.Name), (SupplierSort.Vat, s =&gt; s.Vat))
    ///     </code>
    /// </remarks>
    /// <typeparam name="TSort">The page's enum of the list's sortable columns.</typeparam>
    /// <param name="sort">The page's own column property: <c>Sort</c>.</param>
    /// <param name="direction">The page's own direction property: <c>Dir</c>.</param>
    /// <param name="sortMember">Filled by the compiler: the column property's name, which says its query key.</param>
    /// <param name="directionMember">Filled by the compiler: the direction property's name, which says its query key.</param>
    /// <returns>This table.</returns>
    public UiTable SortIn<TSort>(
        TSort sort,
        SortDirection direction,
        [CallerArgumentExpression(nameof(sort))] string sortMember = "",
        [CallerArgumentExpression(nameof(direction))] string directionMember = "")
        where TSort : struct, Enum
    {
        var address = Address();
        address.Sorting = UiTableSort.Of(sort, sortMember);
        address.Direction = UiTableSort.Of(direction, directionMember);
        return this;
    }

    /// <summary>
    ///     Keeps the page of the list in the page's address, under <paramref name="page" />: a pager of links under the
    ///     rows, drawn as Flux draws it even when they fit on one page, and — when the address names a page past the
    ///     list's end, as it does once the last row of the last page is deleted — a step back to the last page there is.
    /// </summary>
    /// <remarks>
    ///     Not Flux's: an addition the owner approved (2026-11-04) for a list page. The first page is named by leaving the
    ///     key out. The page reads the key as its own query parameter and reads that page of its rows; a sort, and a
    ///     filter of a <see cref="UiFilters" /> before the table, take the list back to its first page.
    ///     <code>
    ///     [QueryParam] public int? Page { get; set; }
    ///
    ///     Ui.Table.Of(listed).PageIn("page", listed.Data?.Total)[…]
    ///     </code>
    /// </remarks>
    /// <param name="page">The query key the page is kept under: <c>"page"</c>.</param>
    /// <param name="total">How many rows the list has in all; <c>null</c> while it is not known, with no pager meanwhile.</param>
    /// <param name="perPage">How many rows a page holds: <see cref="UiPaginator.DefaultPerPage" /> unless the list says otherwise.</param>
    /// <returns>This table.</returns>
    public UiTable PageIn(string page, int? total, int perPage = UiPaginator.DefaultPerPage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentOutOfRangeException.ThrowIfLessThan(perPage, 1);
        var address = Address();
        address.PageKey = page;
        address.Total = total;
        address.PerPage = perPage;
        return this;
    }

    /// <summary>
    ///     What the one row of a list with no rows says: <paramref name="nothingYet" /> while nothing is in it,
    ///     <paramref name="noMatch" /> while what narrows it leaves nothing.
    /// </summary>
    /// <remarks>
    ///     Not Flux's: an addition the owner approved (2026-11-04) for a list page. The list is narrowed while the page's
    ///     address holds a key that narrows it — a filter, a tab, a search; not the table's own sort or page, an open
    ///     <see cref="UiEditorDialog" />'s key, a <c>rask-*</c> key, or a page's own order (a value naming a sortable
    ///     heading's key, or <c>asc</c>/<c>desc</c>) — or a
    ///     <see cref="UiFilters" /> before the table has a filter in force. The headings stay above the row, and the row
    ///     reaches across every column.
    ///     <code>
    ///     Ui.Table.Of(drivers).Empty("No drivers yet.", "No driver matches the filters.")[…]
    ///     </code>
    /// </remarks>
    /// <param name="nothingYet">What the row says of a list with nothing in it yet.</param>
    /// <param name="noMatch">What it says when the filters leave nothing; <paramref name="nothingYet" /> when not given.</param>
    /// <returns>This table.</returns>
    public UiTable Empty(Component? nothingYet, Component? noMatch = null)
    {
        var address = Address();
        address.NothingYet = nothingYet;
        address.NoMatch = noMatch;
        // A table whose rows are the page's own, not a query's, has them all: its empty row shows when it has none.
        _query ??= new UiTableLoad();
        return this;
    }

    /// <summary>The keys a filter change writes beside its own so the list starts at its first page.</summary>
    internal KeyValuePair<string, string?>[] FirstPage() => _address?.FirstPage() ?? [];

    private UiTableAddress Address() => _address ??= new UiTableAddress();

    // A list whose address names a page past its end — its last row deleted, or the address typed — goes on from its last
    // page, replacing the address, as a page that sends the reader on as it mounts does. Only where there is an address
    // to move: a table rendered on its own has none.
    private void StepBack(RouteState? route)
    {
        if (route is not null && _address?.StepBack(route) is { } page && _address.PageKey is { } key)
        {
            Go.With(key, page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null);
        }
    }
}
