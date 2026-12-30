namespace Rask.Old;

/// <summary>
///     <c>Ui.Pagination.Paginator(shown)</c>: a pager drawn from the page a query read — <c>await
///     Supplier.OrderBy(s =&gt; s.Name).Paginate(page, 15)</c> — its number, its size and the total as they are.
/// </summary>
public static class UiPaginationRowPage
{
    /// <summary>The pager of <paramref name="page" />: where it is in its list, and how far the list runs.</summary>
    /// <remarks>
    ///     <code>
    ///     Ui.Table.Paginate(Ui.Pagination.Paginator(shown).OnPage(n =&gt; _page = n))[…]
    ///     </code>
    /// </remarks>
    /// <param name="pagination">The pager's entry.</param>
    /// <param name="page">The page shown.</param>
    /// <typeparam name="T">A row.</typeparam>
    /// <returns>The pager.</returns>
    public static UiPagination Paginator<T>(this RaskSeed_UiPagination pagination, RowPage<T> page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return pagination.Paginator(new UiPaginator { Page = page.Number, PerPage = page.Size, Total = page.Total });
    }
}
