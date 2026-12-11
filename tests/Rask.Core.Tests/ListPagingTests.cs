namespace Rask.Core.Tests;

/// <summary>A page of a list that holds itself inside sense.</summary>
public sealed class ListPagingTests
{
    [Fact]
    public void A_page_holds_its_number_size_and_total_at_least_where_a_list_starts()
    {
        var page = new RowPage<int>([], total: -3, number: 0, size: 0);

        var held = (page.Total, page.Number, page.Size);

        Assert.Equal((0, 1, 1), held);
    }
}
