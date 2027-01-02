using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Core.Tests.Globalization;

// Several branches add RaskString keys at once, and a key may pin its value past theirs: two keys of one value would
// share a translation and an English cache slot.
[Collection(CultureCollection.Name)]
public sealed class RaskStringKeysTests
{
    [Fact]
    public void Every_key_has_a_value_of_its_own()
    {
        var names = Enum.GetNames<RaskString>();

        var shared = names.GroupBy(name => (int)Enum.Parse<RaskString>(name)).Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group)}").ToList();

        Assert.Empty(shared);
    }

    [Fact]
    [RestoreCulture]
    public void A_key_pinned_past_a_gap_is_still_written_with_its_values()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var key = RaskString.PhoneNationalPrefixAfterCountryCode;

        var text = RaskStrings.Get(key, "Leave out the national prefix {1} after +{0}: {2}.", 36, "06", "+36 30 123 4567");

        Assert.Equal("Leave out the national prefix 06 after +36: +36 30 123 4567.", text);
    }
}
