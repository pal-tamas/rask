using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

/// <summary>When a query's key — the values its lambda reads — still names the same cell.</summary>
public sealed class QuerySiteTests
{
    [Fact]
    public void Keys_holding_equal_values_are_the_same()
    {
        object?[] before = [2, "open", null];
        object?[] now = [2, "open", null];

        var same = QuerySite.SameKey(before, now);

        Assert.True(same);
    }

    [Fact]
    public void A_key_is_the_same_as_itself()
    {
        object?[] key = [2];

        var same = QuerySite.SameKey(key, key);

        Assert.True(same);
    }

    [Theory]
    [InlineData("another value")]
    [InlineData("another length")]
    [InlineData("no key before")]
    [InlineData("no key now")]
    public void Keys_differing_in_a_value_or_a_length_or_missing_one_side_are_not_the_same(string difference)
    {
        var (before, now) = Keys(difference);

        var same = QuerySite.SameKey(before, now);

        Assert.False(same);
    }

    private static (object?[]? Before, object?[]? Now) Keys(string difference) => difference switch
    {
        "another value" => ([2], [3]),
        "another length" => ([2], [2, "open"]),
        "no key before" => (null, [2]),
        _ => ([2], null),
    };
}
