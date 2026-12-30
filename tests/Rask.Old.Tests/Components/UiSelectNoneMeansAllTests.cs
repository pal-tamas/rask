using Rask.Core;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>.NoneMeansAll()</c> on <c>Ui.Select</c> and <c>Ui.Pillbox</c>: a filter whose empty answer is every row says
///     the catalog's "All" while nothing is picked, and a select clears back to it.
/// </summary>
[Collection(AskedSearchCollection.Name)]
public sealed partial class UiSelectNoneMeansAllTests
{
    private const string ClearButton = "[aria-label=\"Clear selected\"]";

    private static readonly Ui.Choice<int>[] Companies = [new(3, "Walther"), new(1, "Bergmann")];

    private sealed class Filter
    {
        public int? CompanyId { get; set; } = 1;

        public int Floor { get; set; } = 1;

        public List<int> CompanyIds { get; set; } = [];
    }

    private static string Placeholder(Rendered page, string selector) => page.FindAll(selector)[0].TextContent.Trim();

    [Fact]
    public void A_select_whose_empty_answer_is_every_row_says_all_and_is_cleared()
    {
        var filter = new Filter();

        var page = Rendered.Render(() => Ui.Select.Bind(() => filter.CompanyId).Choices(Companies).NoneMeansAll());

        Assert.Equal("All", Placeholder(page, "[data-ui-select-placeholder]"));
        Assert.True(page.Exists(ClearButton));
    }

    [Fact]
    public void In_Hungarian_all_is_the_catalogs()
    {
        var filter = new Filter { CompanyId = null };

        var placeholder = KitCulture.In(
            "hu", () => Placeholder(Rendered.Render(() => Ui.Select.Bind(() => filter.CompanyId).Choices(Companies).NoneMeansAll()), "[data-ui-select-placeholder]"));

        Assert.Equal("Mind", placeholder);
    }

    [Fact]
    public void A_placeholder_and_a_clearable_the_page_writes_win_before_it_or_after_it()
    {
        var filter = new Filter();

        var before = Rendered.Render(() => Ui.Select.Bind(() => filter.CompanyId).Placeholder("Any company").Clearable(false).Choices(Companies).NoneMeansAll());
        var after = Rendered.Render(() => Ui.Select.Bind(() => filter.CompanyId).Choices(Companies).NoneMeansAll().Placeholder("Any company").Clearable(false));

        Assert.Equal("Any company", Placeholder(before, "[data-ui-select-placeholder]"));
        Assert.False(before.Exists(ClearButton));
        Assert.Equal("Any company", Placeholder(after, "[data-ui-select-placeholder]"));
        Assert.False(after.Exists(ClearButton));
    }

    [Fact]
    public void A_select_of_a_value_that_cannot_be_nothing_is_refused_with_what_to_bind()
    {
        var filter = new Filter();

        var failure = Assert.ThrowsAny<Exception>(() => Rendered.Render(() => Ui.Select.Bind(() => filter.Floor).Choices(Companies).NoneMeansAll()));

        Assert.Contains("NoneMeansAll() needs a member that can hold nothing: bind an int? or a collection.", failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_pillbox_whose_empty_answer_is_every_row_says_all()
    {
        var filter = new Filter();

        var page = Rendered.Render(() => Ui.Pillbox.Bind(() => filter.CompanyIds).Choices(Companies).NoneMeansAll());

        Assert.Equal("All", Placeholder(page, "[data-ui-pillbox-placeholder]"));
    }

    [Fact]
    public void A_pillboxs_own_placeholder_wins_after_it()
    {
        var filter = new Filter();

        var page = Rendered.Render(() => Ui.Pillbox.Bind(() => filter.CompanyIds).Choices(Companies).NoneMeansAll().Placeholder("Every company"));

        Assert.Equal("Every company", Placeholder(page, "[data-ui-pillbox-placeholder]"));
    }
}
