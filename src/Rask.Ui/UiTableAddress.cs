using System.Globalization;
using Microsoft.Extensions.Primitives;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask;

/// <summary>
///     What a list's table keeps in the page's address (<c>Ui.Table.SortIn(…)</c>, <c>PageIn(…)</c>): the sorted
///     column and which way it runs, the page, and from those, the pager, the step back past a list's new end, and which
///     of its two empty rows (<c>Empty(…)</c>) the list calls for.
/// </summary>
/// <remarks>
///     The address is read as the table renders and again as a heading is pressed, so two quick presses each turn the
///     sort the address holds by then. A move writes only the table's own keys; every other key the address holds — a
///     filter, a tab — stays.
/// </remarks>
internal sealed class UiTableAddress
{
    /// <summary>The page's column parameter, or <c>null</c> when the list sorts by one column alone.</summary>
    internal UiTableSort? Sorting { get; set; }

    /// <summary>The page's direction parameter, or <c>null</c> when the table keeps no sort.</summary>
    internal UiTableSort? Direction { get; set; }

    /// <summary>The key of the page, counted from one and left out for the first.</summary>
    internal string? PageKey { get; set; }

    /// <summary>How many rows the list has in all; <c>null</c> until it is known.</summary>
    internal int? Total { get; set; }

    /// <summary>How many rows a page holds.</summary>
    internal int PerPage { get; set; } = UiPaginator.DefaultPerPage;

    /// <summary>What the empty row says of a list with nothing in it yet.</summary>
    internal Component? NothingYet { get; set; }

    /// <summary>What the empty row says when what narrows the list leaves nothing.</summary>
    internal Component? NoMatch { get; set; }

    /// <summary>The address of the work in progress, or <c>null</c> with no route (a component rendered on its own).</summary>
    internal static RouteState? Route() => LiveRenderContext.Current?.Services?.GetService(typeof(RouteState)) as RouteState;

    /// <summary>The page the address names: one when it names none, or none that is a page.</summary>
    internal int Page(RouteState? route) =>
        int.TryParse(Read(route, PageKey), NumberStyles.None, CultureInfo.InvariantCulture, out var page) && page > 1 ? page : 1;

    /// <summary>
    ///     The page to step back to: the address names a page past the list's last — its last row was just deleted, or
    ///     the address was typed — so the list is shown from the last page it has.
    /// </summary>
    internal int? StepBack(RouteState? route) =>
        PageKey is not null && Total is { } total && Page(route) > LastPage(total) ? LastPage(total) : null;

    /// <summary>
    ///     The pager under the rows, a link per page: drawn as Flux draws it, a list on one page included ("Showing 1 to 3
    ///     of 3 results"). None while the total is unknown, or for an empty list, whose one row says why.
    /// </summary>
    /// <remarks>
    ///     Keyed by the address its links are written from. A pager's links are no prop it compares, so a sort or a
    ///     filter that left the page, the size and the total as they were found the old pager equal and kept its links,
    ///     which had dropped the new keys: Next led to <c>?page=2</c> without the sort. A new address is a new pager.
    /// </remarks>
    internal Component? Pager(RouteState? route) =>
        PageKey is null || Total is not { } total || total <= 0
            ? null
            : Ui.Pagination.Paginator(new UiPaginator { Page = Page(route), PerPage = Size, Total = total })
                .Href(page => Link(route, page))
                .Key("ui-pager:" + Link(route, 1));

    /// <summary>The keys a move to the list's first page writes: its page taken out.</summary>
    internal KeyValuePair<string, string?>[] FirstPage() => PageKey is { } key ? [new(key, null)] : [];

    /// <summary>
    ///     What the empty row says: <see cref="NoMatch" /> while the list is narrowed — the address holds a key that
    ///     narrows it, or the <see cref="UiFilters" /> that drives it has a filter in force — otherwise
    ///     <see cref="NothingYet" />.
    /// </summary>
    /// <remarks>
    ///     A key narrows the list unless it is the table's own (its sort, direction and page), the key of a
    ///     <see cref="UiEditorDialog" /> (an open <c>?new=new</c> or <c>?edit=7</c> sits over the list and filters
    ///     nothing), one of Rask's own <c>rask-*</c> keys, or the order a page keeps there by its own
    ///     <see cref="UiTableColumn.OnSort" />: a key whose value names a sortable heading's column or key (<c>?sort=code</c>)
    ///     or a direction (<c>ascending</c>, <c>descending</c>).
    /// </remarks>
    internal Component? Says(RouteState? route, UiFilters? filters, IEnumerable<Component?>? parts) =>
        NoMatch is not null && (filters is { Active: > 0 } || Narrowed(route, parts)) ? NoMatch : NothingYet;

    /// <summary>
    ///     Marks the sortable headings from the address — the column it names, or the first the page marked sorted, or the
    ///     first sortable — and makes each a button that moves the address, unless the page answers its press itself.
    /// </summary>
    /// <param name="parts">The table's parts, its headings among them.</param>
    /// <param name="route">The address.</param>
    /// <exception cref="InvalidOperationException">The page sorts by several columns, and a sortable heading names none.</exception>
    internal void Sort(IEnumerable<Component?>? parts, RouteState? route)
    {
        if (Direction is null)
        {
            return;
        }

        var columns = Sortable(parts);
        if (columns.Count == 0)
        {
            return;
        }

        var first = columns.Find(column => column.Sorted is true) ?? columns[0];
        var sorted = Sorting is { Now: var named } ? columns.Find(column => Equals(Column(column), named)) ?? first : first;
        var descending = Direction.Now is SortDirection.Descending;
        foreach (var column in columns)
        {
            column.Sorted = ReferenceEquals(column, sorted);
            column.Direction = column.Sorted is true && descending ? SortDirection.Descending : SortDirection.Ascending;
            if (!column.OnSort.HasValue)
            {
                var by = Sorting is null ? null : Column(column);
                column.OnSort = new Callback(() => Turn(by));
                BuilderRuntime.MarkCallbacks(column);
            }

            BuilderRuntime.MarkChanged(column);
        }
    }

    // A press on a heading: the sorted column turns round, another starts ascending — and the list starts at its first
    // page. What the page starts with is named by leaving its key out, as the first page is.
    private void Turn(Enum? column)
    {
        var route = Navigator.RequireCurrent().Route;
        var sorted = Sorting is null || Equals(Sorting.Read(route), column);
        var turned = sorted && Direction!.Read(route) is SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;
        var move = new List<KeyValuePair<string, string?>>(3) { new(Direction!.Key, Direction.Write(turned)) };
        if (Sorting is not null && column is not null)
        {
            move.Add(new(Sorting.Key, Sorting.Write(column)));
        }

        move.AddRange(FirstPage());
        Go.With([.. move]);
    }

    // Whether the address holds a key that narrows the list — a filter, a tab, a search: not the table's own, not a
    // dialog's over it, not Rask's, and not the order a page keeps there by its own OnSort.
    private bool Narrowed(RouteState? route, IEnumerable<Component?>? parts)
    {
        if (route is null)
        {
            return false;
        }

        var addresses = UiListAddresses.Of(route);
        HashSet<string>? orders = null;
        foreach (var (key, value) in route.Query)
        {
            if (StringValues.IsNullOrEmpty(value) || Own(key) || addresses.IsDialog(key) || IsRasks(key))
            {
                continue;
            }

            orders ??= Orders(parts);
            if (!value.All(one => one is not null && orders.Contains(one)))
            {
                return true;
            }
        }

        return false;
    }

    private bool Own(string key) => Is(key, PageKey) || Is(key, Sorting?.Key) || Is(key, Direction?.Key);

    private static bool IsRasks(string key) => key.StartsWith("rask-", StringComparison.OrdinalIgnoreCase);

    // The values that say how the list is ordered, not what is in it: each sortable heading's column or key, and either
    // direction.
    private static HashSet<string> Orders(IEnumerable<Component?>? parts)
    {
        var orders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            UiTableSort.Word(SortDirection.Ascending), UiTableSort.Word(SortDirection.Descending),
        };
        foreach (var column in Sortable(parts))
        {
            if (column.SortsBy is { } by)
            {
                orders.Add(UiTableSort.Word(by));
            }
            else if (Convert.ToString(column.Key, CultureInfo.InvariantCulture) is { Length: > 0 } name)
            {
                orders.Add(name);
            }
        }

        return orders;
    }

    private static bool Is(string key, string? own) => own is not null && string.Equals(key, own, StringComparison.OrdinalIgnoreCase);

    private int Size => Math.Max(PerPage, 1);

    private int LastPage(int total) => Math.Max(1, (Math.Max(total, 0) + Size - 1) / Size);

    // Where a page lives: this page with the key written, the first named by leaving it out.
    private RouteUrl Link(RouteState? route, int page)
    {
        var value = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null;
        return route?.With([new KeyValuePair<string, string?>(PageKey!, value)])
               ?? new RouteUrl(value is null ? "?" : "?" + Uri.EscapeDataString(PageKey!) + "=" + value);
    }

    private static List<UiTableColumn> Sortable(IEnumerable<Component?>? parts) =>
    [
        .. (parts ?? []).OfType<UiTableColumns>()
            .SelectMany(headings => headings.Children ?? [])
            .OfType<UiTableColumn>()
            .Where(column => column.Sortable is true),
    ];

    private static string? Read(RouteState? route, string? key) =>
        key is not null && route is not null && route.Query.TryGetValue(key, out var value) && !StringValues.IsNullOrEmpty(value)
            ? value.ToString()
            : null;

    private static Enum Column(UiTableColumn column) =>
        column.SortsBy ?? throw new InvalidOperationException(
            "Ui.Table.SortIn(Sort, Dir) sorts by the column the page's Sort names, and a sortable heading names none. Give "
            + "each one its member of the sort enum: Ui.TableColumn.Sortable(SupplierSort.Name)[\"Name\"].");
}
