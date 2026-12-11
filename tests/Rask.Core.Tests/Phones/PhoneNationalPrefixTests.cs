using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Phones;
using Rask.Core.Tests.Globalization;

namespace Rask.Core.Tests.Phones;

// The sentence goes through the process-wide string chain, so these share the culture tests' collection.
[Collection(CultureCollection.Name)]
public sealed class PhoneNationalPrefixTests
{
    [Theory]
    [InlineData("+36 06 30 123 4567", "HU", "+36 30 123 4567")]
    [InlineData("0036 06 30 123 4567", "HU", "+36 30 123 4567")]
    [InlineData("+36 06 1 234 5678", "AT", "+36 1 234 5678")]
    [InlineData("+43 0664 1234567", "HU", "+43 664 1234567")]
    public void A_national_prefix_after_the_calling_code_is_refused_on_its_own_with_the_number_it_means(string typed, string home, string meant)
    {
        var text = typed;

        var (parsed, suggested) = (PhoneNumber.TryParse(text, home, out _, out var refusal), PhoneNumber.Meant(text, home));

        Assert.False(parsed);
        Assert.Equal(PhoneRefusal.NationalPrefixAfterCountryCode, refusal);
        Assert.Equal(meant, suggested!.International);
    }

    [Theory]
    [InlineData("+36 06 12")]
    [InlineData("+36 06 30 123 456")]
    [InlineData("+36 30 123 4567")]
    [InlineData("06 30 123 4567")]
    [InlineData("+39 06 1234 5678")]
    [InlineData(null)]
    public void A_number_without_that_mistake_is_never_told_to_leave_a_prefix_out(string? typed)
    {
        var text = typed;

        var (meant, sentence) = (PhoneNumber.Meant(text, "HU"), PhoneMessages.NationalPrefixAfterCountryCode(text, "HU"));

        Assert.Null(meant);
        Assert.Null(sentence);
    }

    [Fact]
    public void The_hungarian_sentence_names_the_calling_code_the_prefix_and_the_number_meant()
    {
        var template = CoreHungarian.Instance.Get(RaskString.PhoneNationalPrefixAfterCountryCode, "hu-HU")!;

        var said = string.Format(CultureInfo.GetCultureInfo("hu-HU"), template, 36, "06", "+36 30 123 4567");

        Assert.Equal("A +36 után ne írja be a 06 előhívót: +36 30 123 4567.", said);
    }

    [Fact]
    [RestoreCulture]
    public void With_no_translation_the_sentence_is_the_frameworks_english()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

        var said = PhoneMessages.NationalPrefixAfterCountryCode("+36 06 30 123 4567", "HU");

        Assert.Equal("Leave out the national prefix 06 after +36: +36 30 123 4567.", said);
    }
}
