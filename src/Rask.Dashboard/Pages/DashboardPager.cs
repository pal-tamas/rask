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
                    Ui.PaginationItem.Key("previous")[Page == 0 ? Ui.PaginationPrevious : Ui.PaginationPrevious.OnClick(() => Go(Page - 1))],
                    Around(last).Select(Step),
                    Ui.PaginationItem.Key("next")[Page == last ? Ui.PaginationNext : Ui.PaginationNext.OnClick(() => Go(Page + 1))]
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

    private Component Step(int page, int at) =>
        page < 0
            ? Ui.PaginationItem.Key("gap-" + at)[Ui.PaginationEllipsis]
            : Ui.PaginationItem.Key(page)[Ui.PaginationLink.IsActive(page == Page).OnClick(() => Go(page))[$"{page + 1}"]];

    private Task Go(int page) => OnPage.Invoke(page).AsTask();
}
