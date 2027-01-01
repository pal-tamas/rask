using Rask.Core.Routing;

namespace Rask.Dashboard.Pages;

/// <summary>Under a table: which of its rows are shown, and the way to the others. Nothing for one page of them.</summary>
internal sealed partial class DashboardPager : Component
{
    /// <summary>The page shown, from 0.</summary>
    public int Page { get; set; }

    /// <summary>How many rows a page has.</summary>
    public int PerPage { get; set; }

    /// <summary>How many rows there are.</summary>
    public int Total { get; set; }

    /// <summary>Raised with the page asked for, from 0.</summary>
    public Callback<int> OnPage { get; set; }

    /// <summary>The address of a page, from 0, where paging is a navigation: the pager is links then, and raises nothing.</summary>
    public Fn<int, RouteUrl>? To { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var last = DashboardParts.LastPageIndex(Total, PerPage);
        if (last == 0)
        {
            return null;
        }

        return Div.Class("flex flex-wrap items-center justify-between gap-4")[
            P.Class("text-sm text-muted-foreground")[$"{Page * PerPage + 1}–{Math.Min((Page + 1) * PerPage, Total)} of {Total}"],
            Ui.Pagination.Class("mx-0 w-auto")[
                Ui.PaginationContent[
                    Ui.PaginationItem.Key("previous")[Previous()],
                    Around(last).Select(Step),
                    Ui.PaginationItem.Key("next")[Next(last)]
                ]
            ]
        ];
    }

    // The first page, the last, and the ones beside this one; -1 where pages are left out.
    private IEnumerable<int> Around(int last)
    {
        var before = -1;
        for (var page = 0; page <= last; page++)
        {
            if (page != 0 && page != last && Math.Abs(page - Page) > 1)
            {
                continue;
            }

            if (page - before > 1)
            {
                yield return -1;
            }

            yield return before = page;
        }
    }

    private UiPaginationPrevious Previous()
    {
        if (Page == 0)
        {
            return Ui.PaginationPrevious;
        }

        return To is { } to ? Ui.PaginationPrevious.Href(to.Invoke(Page - 1)) : Ui.PaginationPrevious.OnClick(() => Go(Page - 1));
    }

    private UiPaginationNext Next(int last)
    {
        if (Page == last)
        {
            return Ui.PaginationNext;
        }

        return To is { } to ? Ui.PaginationNext.Href(to.Invoke(Page + 1)) : Ui.PaginationNext.OnClick(() => Go(Page + 1));
    }

    private Component Step(int page, int at)
    {
        if (page < 0)
        {
            return Ui.PaginationItem.Key("gap-" + at)[Ui.PaginationEllipsis];
        }

        var link = Ui.PaginationLink.IsActive(page == Page);
        return Ui.PaginationItem.Key(page)[(To is { } to ? link.Href(to.Invoke(page)) : link.OnClick(() => Go(page)))[$"{page + 1}"]];
    }

    private Task Go(int page) => OnPage.Invoke(page).AsTask();
}
