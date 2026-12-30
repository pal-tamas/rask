using Rask.Core.Globalization;

namespace Rask.Core.Tests.Globalization;

/// <summary>
///     Core says a refusal's and a field rule's sentences in Hungarian itself — an app with no Rask.Old control (an API,
///     a job host) refuses in Hungarian too.
/// </summary>
public sealed class CoreHungarianTests
{
    [Theory]
    [InlineData(RaskString.ValidationRequired, "Kötelező kitölteni.")]
    [InlineData(RaskString.ValidationChangedSince, "Közben más módosította. Töltse be újra, és próbálja meg ismét.")]
    [InlineData(RaskString.ValidationInUse, "Még használatban van, ezért nem törölhető. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.")]
    [InlineData(RaskString.ValidationInUseBy, "A {0} nem törölhető, mert {1} hivatkozik rá. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.")]
    [InlineData(RaskString.ValidationTooLong, "Maximum {0} karakter hosszúnak kell lennie.")]
    [InlineData(RaskString.MoneyCurrencyMismatch, "{0} és {1} nem számolható össze.")]
    [InlineData(RaskString.AccountNameTaken, "Ezzel a névvel már egy másik fiók lép be.")]
    [InlineData(RaskString.AccountPasswordTooShort, "A jelszónak legalább {0} karakter hosszúnak kell lennie.")]
    [InlineData(RaskString.ValidationTaxNumber, "Érvényes adószámot adjon meg, pl. {0}.")]
    [InlineData(RaskString.ValidationIban, "Érvényes bankszámlaszámot adjon meg, pl. {0}.")]
    [InlineData(RaskString.PhoneNationalPrefixAfterCountryCode, "A +{0} után ne írja be a {1} előhívót: {2}.")]
    [InlineData(RaskString.ValidationOverlapsWith, "Ütközik ezzel: {0}, {1}.")]
    [InlineData(RaskString.RangeOpenEnded, "{0} – határozatlan ideig")]
    [InlineData(RaskString.ChangedMeanwhileReread, "Közben valaki módosította. Frissítettük – nézze át, és próbálja újra.")]
    [InlineData(RaskString.DeletedAlready, "Ezt közben valaki már törölte.")]
    [InlineData(RaskString.DeletedMeanwhile, "Ezt közben valaki törölte.")]
    public void A_refusal_sentence_is_hungarian_with_no_kit(RaskString key, string hungarian)
    {
        var said = CoreHungarian.Instance.Get(key, "hu-HU");

        Assert.Equal(hungarian, said);
    }

    [Fact]
    public void It_says_nothing_in_another_language_nor_for_the_kits_own_words()
    {
        var english = CoreHungarian.Instance.Get(RaskString.ValidationRequired, "en-US");
        var kits = CoreHungarian.Instance.Get(RaskString.PaginationSummary, "hu");

        Assert.Null(english);
        Assert.Null(kits);
    }

    public static TheoryData<RaskString> EveryKey => new(Enum.GetValues<RaskString>());

    [Theory]
    [MemberData(nameof(EveryKey))]
    public void Every_hungarian_sentence_core_says_is_a_template_its_values_fit(RaskString key)
    {
        var said = CoreHungarian.Instance.Get(key, "hu");

        // Core says the refusals, a key, money, a phone number and an account; the kit's own words are the kit's.
        if (said is not null)
        {
            var template = System.Text.CompositeFormat.Parse(said);
            Assert.False(string.IsNullOrWhiteSpace(said));
            Assert.InRange(template.MinimumArgumentCount, 0, 3);
            Assert.Equal(said, CoreHungarian.Instance.Get(key, "hu-HU"));
        }

        Assert.Null(CoreHungarian.Instance.Get(key, "de-DE"));
    }
}
