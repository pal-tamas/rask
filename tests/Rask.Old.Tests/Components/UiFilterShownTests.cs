using Rask.Core;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.Filter.Shown(choices, ids)</c>: a filter's badge says the words of the rows its select or pillbox offers,
///     by the ids it holds.
/// </summary>
public sealed partial class UiFilterShownTests
{
    private static readonly Ui.Choice<int>[] Vehicles = [new(1, "ABC-123"), new(2, "DEF-456"), new(3, "GHI-789")];

    private static Rendered Badges(IEnumerable<int>? ids)
    {
        var filters = Ui.Filters[Ui.Filter.Label("Vehicles").Shown(Vehicles, ids)];
        return Rendered.Render(() => Main[filters, filters.Badges]);
    }

    [Fact]
    public void One_id_is_said_by_its_rows_name()
    {
        int[] ids = [2];

        var page = Badges(ids);

        Assert.Equal("Vehicles: DEF-456", page.TextOf("[data-ui-filters-badges] [data-ui-badge] > span"));
    }

    [Fact]
    public void Several_ids_are_counted_and_listed_in_their_order_with_an_unknown_one_as_a_question_mark()
    {
        int[] ids = [3, 9, 1];

        var page = Badges(ids);

        Assert.Equal("Vehicles: 3 selected", page.TextOf("[data-ui-filters-badges] > [data-ui-tooltip] > [data-ui-badge] > span"));
        Assert.Equal("GHI-789, ?, ABC-123", page.TextOf("[data-ui-filters-badges] > [data-ui-tooltip] > [data-ui-tooltip-content]"));
    }

    [Fact]
    public void No_ids_leave_the_filter_out_of_force()
    {
        IEnumerable<int>? none = null;

        var (ofNull, ofEmpty) = (Badges(none), Badges([]));

        Assert.False(ofNull.Exists("[data-ui-filters-badges]"));
        Assert.False(ofEmpty.Exists("[data-ui-filters-badges]"));
    }
}
