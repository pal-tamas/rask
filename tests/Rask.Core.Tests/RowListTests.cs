using System.Globalization;
using Rask.Values;

namespace Rask.Core.Tests;

/// <summary>Rows an app holds in memory are ordered and paged by the words a query is: by the member the address names, a page at a time.</summary>
public sealed class RowListTests
{
    private static readonly Rate[] Rates =
    [
        new("b", "Zürich", 3, Country.HU),
        new("a", "Ángyán", 1, Country.DE),
        new("c", "Csaba", 2, Country.AT),
        new("d", "Cukor", null, null),
    ];

    [Theory]
    [InlineData("name", SortDirection.Ascending, "adcb")] // Hungarian: Á with A, Cs after Cu
    [InlineData("Name", SortDirection.Descending, "bcda")]
    [InlineData("units", SortDirection.Ascending, "dacb")]
    [InlineData("from", SortDirection.Ascending, "dcba")] // none, Ausztria, Magyarország, Németország
    [InlineData(null, SortDirection.Ascending, "bacd")]
    [InlineData("nothing", SortDirection.Descending, "bacd")]
    [InlineData("Same", SortDirection.Descending, "bacd")] // a member with no order
    public void Rows_come_by_the_member_the_address_names_in_the_readers_order(string? sort, SortDirection direction, string codes)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu"); // the reader's, for this test

        var ordered = Rates.OrderBy(sort, direction);

        Assert.Equal(codes, string.Concat(ordered.Select(r => r.Code)));
    }

    [Fact]
    public void What_follows_decides_between_equal_rows_or_is_the_order()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu"); // the reader's, for this test

        var unnamed = Rates.OrderBy(null, SortDirection.Ascending).ThenByDescending(r => r.Code);
        var had = Rates.OrderBy(r => r.Units is null).OrderBy("nothing", SortDirection.Ascending).ThenBy(r => r.Code);

        Assert.Equal("dcba", string.Concat(unnamed.Select(r => r.Code)));
        Assert.Equal("abcd", string.Concat(had.Select(r => r.Code)));
    }

    [Theory]
    [InlineData(1, "ba", 1)]
    [InlineData(2, "cd", 2)]
    [InlineData(0, "ba", 1)]
    [InlineData(9, "cd", 2)]
    public void A_page_holds_its_rows_the_total_and_its_place(int number, string codes, int place)
    {
        var page = Rates.Paginate(number, 2);

        Assert.Equal((codes, 4, place, 2), (string.Concat(page.Rows.Select(r => r.Code)), page.Total, page.Number, page.Size));
        Assert.Equal((0, 1), (Array.Empty<Rate>().Paginate(3, 2).Total, Array.Empty<Rate>().Paginate(3, 2).Number));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rates.Paginate(1, 0));
    }

    [Fact]
    public void A_page_made_into_other_rows_keeps_its_total_and_its_place()
    {
        var page = Rates.Paginate(2, 3).Select(r => r.Name);

        Assert.Equal(["Cukor"], page.Rows);
        Assert.Equal((4, 2, 3), (page.Total, page.Number, page.Size));
    }

    private sealed record Rate(string Code, string Name, int? Units, Country? From)
    {
        public object Same => this;
    }
}
