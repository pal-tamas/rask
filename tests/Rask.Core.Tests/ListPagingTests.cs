namespace Rask.Core.Tests;

/// <summary>A list's direction read from the text its address keeps, and a page that holds itself inside sense.</summary>
public sealed class ListPagingTests
{
    [Theory]
    [InlineData("desc")]
    [InlineData("DESC")]
    [InlineData(" desc ")]
    public void Desc_in_any_case_is_descending(string written)
    {
        var read = SortDirection.Of(written);

        Assert.Equal(SortDirection.Descending, read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("asc")]
    [InlineData("descending")]
    [InlineData("down")]
    public void Anything_but_desc_is_ascending(string? written)
    {
        var read = SortDirection.Of(written);

        Assert.Equal(SortDirection.Ascending, read);
    }

    [Fact]
    public void A_page_holds_its_number_size_and_total_at_least_where_a_list_starts()
    {
        var page = new RowPage<int>([], total: -3, number: 0, size: 0);

        var held = (page.Total, page.Number, page.Size);

        Assert.Equal((0, 1, 1), held);
    }
}
