using Rask.Core.Live;
using Rask.Values;

namespace Rask.Core.Tests.Live;

/// <summary>
///     What a page shows of an aggregate is found in what its query handed the component: the row itself, a list of
///     them, a row of the app's own holding them, or a row of the app's own a query reading the aggregate alone projected
///     with its version — and nothing for an id it does not hold.
/// </summary>
public sealed class ShownScanTests
{
    [Fact]
    public void A_read_face_in_a_list_is_found_by_its_id_at_the_version_it_holds()
    {
        List<CrateRead> rows = [new(1, new RowVersion(3)), new(2, new RowVersion(7))];

        var shown = ShownScan.Find(rows, typeof(Crate), typeof(CrateRead), 2);

        Assert.Equal(new RowVersion(7), shown);
    }

    [Fact]
    public void A_face_held_by_a_row_of_the_apps_own_is_found_through_it()
    {
        var page = new CratePage("first", [new CrateRead(5, new RowVersion(2))]);

        var shown = ShownScan.Find(page, typeof(Crate), typeof(CrateRead), 5);

        Assert.Equal(new RowVersion(2), shown);
    }

    [Fact]
    public void An_id_the_rows_do_not_hold_is_not_shown()
    {
        List<CrateRead> rows = [new(1, new RowVersion(3))];

        var shown = ShownScan.Find(rows, typeof(Crate), typeof(CrateRead), 9);

        Assert.Null(shown);
    }

    [Fact]
    public void A_row_of_another_type_with_the_same_id_is_not_the_aggregate()
    {
        List<OtherRead> rows = [new(1, new RowVersion(3))];

        var shown = ShownScan.Find(rows, typeof(Crate), typeof(CrateRead), 1);

        Assert.Null(shown);
    }

    [Fact]
    public void A_row_projected_by_a_query_reading_the_aggregate_alone_is_found_by_its_own_id_and_version()
    {
        List<CrateLine> rows = [new(1, new RowVersion(3), "one"), new(2, new RowVersion(8), "two")];

        var shown = ShownScan.Find(rows, typeof(Crate), typeof(CrateRead), 2, projected: true);

        Assert.Equal(new RowVersion(8), shown);
    }

    [Fact]
    public void A_projected_row_is_not_read_for_a_query_that_reads_more_than_the_aggregate()
    {
        List<CrateLine> rows = [new(2, new RowVersion(8), "two")];

        var shown = ShownScan.Find(rows, typeof(Crate), typeof(CrateRead), 2);

        Assert.Null(shown);
    }

    [Fact]
    public void A_projected_row_with_no_version_shows_nothing()
    {
        List<CrateName> rows = [new(2, "two")];

        var shown = ShownScan.Find(rows, typeof(Crate), typeof(CrateRead), 2, projected: true);

        Assert.Null(shown);
    }

    private sealed class Crate;

    private sealed record CrateLine(int Id, RowVersion Version, string Label);

    private sealed record CrateName(int Id, string Label);

    private sealed record CrateRead(int Id, RowVersion Version);

    private sealed record OtherRead(int Id, RowVersion Version);

    private sealed record CratePage(string Title, IReadOnlyList<CrateRead> Rows);
}
