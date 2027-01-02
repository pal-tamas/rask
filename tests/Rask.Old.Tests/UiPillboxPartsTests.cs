namespace Rask.OldTests;

/// <summary>A pillbox's parts are its list's parts under the pillbox's names, and a child that is none of them stays as it is.</summary>
public sealed class UiPillboxPartsTests
{
    [Fact]
    public void Each_part_of_a_pillbox_is_the_part_of_the_list_that_draws_it()
    {
        Assert.IsType<UiSelectOption>(UiPillboxParts.Translate(new UiPillboxOption { Key = "a", Value = "a", Label = "A" }));
        Assert.IsType<UiSelectOptionCreate>(UiPillboxParts.Translate(new UiPillboxOptionCreate { MinLength = 2 }));
        Assert.IsType<UiSelectOptionEmpty>(UiPillboxParts.Translate(new UiPillboxOptionEmpty { WhenLoading = "Loading" }));
        Assert.IsType<UiSelectInput>(UiPillboxParts.Translate(new UiPillboxInput { Placeholder = "Add" }));
    }

    [Fact]
    public void A_child_that_is_no_part_stays_as_it_is_and_nothing_stays_nothing()
    {
        var other = new UiPillboxSearch();

        Assert.Same(other, UiPillboxParts.Translate(other));
        Assert.Null(UiPillboxParts.Translate(null));
    }

    [Fact]
    public void The_search_is_the_slots_own_and_the_pillboxs_placeholder_stands_in_where_the_slot_has_none()
    {
        Assert.IsType<UiSelectSearch>(UiPillboxParts.Search(new UiPillboxSearch { Placeholder = "Find" }, "Other"));
        Assert.IsType<UiSelectSearch>(UiPillboxParts.Search(null, "Other"));
    }
}
