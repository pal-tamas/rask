using System.Text.Json;
using Rask.Values;

namespace Rask.Wire.Tests;

/// <summary>An aggregate's RowVersion: compared, never computed, and a number in JSON.</summary>
public class RowVersionTests
{
    [Fact]
    public void Two_versions_are_equal_by_their_number_and_ordered_by_it()
    {
        var first = new RowVersion(1);

        var later = first.Next();
        var same = new RowVersion(1);

        Assert.Equal(new RowVersion(1), first);
        Assert.Equal(new RowVersion(2), later);
        Assert.True(first < later && later > first && first <= same && later >= first && first != later);
        Assert.Equal(-1, first.CompareTo(later));
    }

    [Fact]
    public void A_new_row_starts_at_version_1_and_its_text_is_the_number()
    {
        var first = RowVersion.First;

        var text = first.ToString();

        Assert.Equal(("1", 1), (text, first.Value));
    }

    [Fact]
    public void In_JSON_a_version_is_the_number_it_holds_both_ways()
    {
        var version = new RowVersion(42);

        var json = JsonSerializer.Serialize(new { Version = version });
        var read = JsonSerializer.Deserialize<RowVersion>("7");

        Assert.Equal("{\"Version\":42}", json);
        Assert.Equal(new RowVersion(7), read);
    }
}
