using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Rask.OldTests;

/// <summary>A table shows an enum as its [Display] name says, as its own name where it has none, and a bool, a number and a missing value as words.</summary>
public sealed class UiTableMemberTests
{
    public enum Stage
    {
        Plain,

        [Display(Name = "In progress")]
        Started,
    }

    private sealed record Row(Stage Stage, bool Done, int Count, string? Note);

    private static UiTableMember Of<T>(Expression<Func<Row, T>> member) => UiTableMember.Named(member);

    [Fact]
    public void An_enum_is_written_as_its_display_name_and_as_its_own_name_where_it_has_none()
    {
        var stage = Of(r => r.Stage);

        Assert.Equal("In progress", stage.Text(Stage.Started));
        Assert.Equal("Plain", stage.Text(Stage.Plain));
    }

    [Fact]
    public void A_bool_a_number_and_a_value_that_is_missing_are_written_as_words()
    {
        Assert.Equal("Yes", Of(r => r.Done).Text(true));
        Assert.Equal("No", Of(r => r.Done).Text(false));
        Assert.Equal("–", Of(r => r.Note).Text(null));
        Assert.Equal("1,200", Of(r => r.Count).Text(1200).Replace(' ', ','));
    }

    [Fact]
    public void A_member_that_is_no_property_of_the_row_is_refused()
    {
        Expression<Func<Row, int>> computed = r => r.Count + 1;

        Assert.Throws<ArgumentException>(() => UiTableMember.Named(computed));
    }
}
