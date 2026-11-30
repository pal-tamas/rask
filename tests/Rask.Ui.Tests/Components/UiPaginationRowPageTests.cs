using Rask.Testing;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>A pager drawn from the page a query read, and the direction a table keeps in its address read back.</summary>
public partial class UiPaginationRowPageTests
{
    [Fact]
    public void A_pager_drawn_from_a_page_shows_where_that_page_is()
    {
        var shown = new RowPage<string>(["Cid", "Dan"], 40, 2, 15);

        var pager = Ui.Pagination.Paginator(shown);

        Assert.Equal(new UiPaginator { Page = 2, PerPage = 15, Total = 40 }, pager.Paginator);
        Assert.Contains("Showing 16 to 30 of 40 results", pager.ToHtml(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_direction_a_table_writes_into_the_address_reads_back_as_descending()
    {
        var written = UiTable.Descending;

        var read = SortDirection.Of(written);

        Assert.Equal(SortDirection.Descending, read);
    }
}
