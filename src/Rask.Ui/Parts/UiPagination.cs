namespace Rask;

/// <remarks>
///     <para><b>For a page of rows</b></para>
///     <para>
///         <c>Ui.Pagination.For(Rows)</c> draws which rows are shown of how many, and the way to the others: first, previous, next and last page, as links on the
///         page's own address (<c>?page=3</c>), every other member of the query kept. A link always writes <c>page</c>, and the number shown is the page's own, so a
///         list that opens on its last page, with no <c>page</c> in its address, knows where it is. While the list has no row the navigation is hidden.
///     </para>
/// </remarks>
public sealed partial class UiPagination
{
    private PageOf? _page;
    private bool _asked;

    /// <summary>The page a query holds: <c>Ui.Pagination.For(Rows)</c>. It is hidden while it reads or holds no row.</summary>
    /// <param name="rows">The query that reads the page.</param>
    public UiPagination For<T>(Query<RowPage<T>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return For(rows.State is Loaded<RowPage<T>> loaded ? loaded.Data : null);
    }

    /// <summary>The page itself: <c>Ui.Pagination.For(page)</c>.</summary>
    /// <param name="page">The page shown, or <c>null</c> while there is none.</param>
    public UiPagination For<T>(RowPage<T>? page)
    {
        _asked = true;
        Hidden = page is not { Total: > 0 } ? true : null;
        _page = page is { Total: > 0 } ? new PageOf(page.Number, page.Size, page.Total, page.Rows.Count) : null;
        return this;
    }

    private sealed record PageOf(int Number, int Size, int Total, int Shown);

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => _asked ? null : base.ChildrenArray; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren()
    {
        if (!_asked)
        {
            return base.RenderChildren();
        }

        if (_page is not { } shown || KitAddress.Route is not { } route)
        {
            return [];
        }

        var last = (shown.Total + shown.Size - 1) / shown.Size;
        var first = (shown.Number - 1) * shown.Size;
        return
        [
            Markup.Span.Class("ui-pagination-summary")[RaskStrings.Get(RaskString.PaginationSummary, "Showing {0} to {1} of {2} results", Format.Number(first + 1), Format.Number(first + shown.Shown), Format.Number(shown.Total))],
            Ui.PaginationContent[
                To(route, "first", RaskString.PaginationFirstLabel, "Go to first page", 1, shown.Number > 1, Lucide.ChevronsLeft),
                To(route, "previous", RaskString.PaginationPreviousLabel, "Go to previous page", shown.Number - 1, shown.Number > 1, Lucide.ChevronLeft),
                To(route, "next", RaskString.PaginationNextLabel, "Go to next page", shown.Number + 1, shown.Number < last, Lucide.ChevronRight),
                To(route, "last", RaskString.PaginationLastLabel, "Go to last page", last, shown.Number < last, Lucide.ChevronsRight)],
        ];
    }

    private static Component To(RouteState route, string key, RaskString words, string english, int page, bool leads, LucideIcon icon)
    {
        var button = Ui.Button.Key(key).Outline.IconSm.Aria("label", RaskStrings.Get(words, english));
        return Ui.PaginationItem[(leads ? button.Href(route.With("page", page.ToString(CultureInfo.InvariantCulture))) : button.Disabled())[icon]];
    }
}
