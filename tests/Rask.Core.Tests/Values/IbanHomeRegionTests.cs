using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Tests.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>An account declared with no region: the app's home region decides which domestic number is read.</summary>
public sealed partial record HomeAccount(string Value) : Iban(Value);

// An IBAN declared without a Region reads the domestic account number of the app's home region — the country of its
// first language in Rask:Cultures — and never the visitor's; an IBAN of any country is taken whatever the region. The
// refusal is in the reader's language. The app's language is process-wide, so these take turns with the other culture
// tests.
[Collection(CultureCollection.Name)]
public sealed class IbanHomeRegionTests : IDisposable
{
    private readonly IDisposable _cultures = RaskCulture.UseInFlow(true);

    public IbanHomeRegionTests()
    {

        // Core's own Hungarian, as a fresh process has it: a test before this one may have reset the strings.
        RaskStrings.UseLibrarySource(CoreHungarian.Instance);
    }

    public void Dispose() => _cultures.Dispose();

    [Theory]
    [InlineData("hu-HU")]
    [InlineData("hu")]
    public void A_hungarian_app_reads_a_giro_number_as_its_iban(string language)
    {
        var account = InApp(new RaskCultureOptions { SupportedCultures = { Culture.Of(language), Culture.En } }, static () => HomeAccount.Create("11773016-11111018"));

        var forms = (account.Value, account.Region, account.Domestic);

        Assert.Equal(("HU42117730161111101800000000", Country.HU, "11773016-11111018"), forms);
    }

    [Fact]
    public void An_app_of_another_country_takes_only_ibans()
    {
        var giro = InApp(new RaskCultureOptions { SupportedCultures = { Culture.DeDE, Culture.HuHU } }, static () => HomeAccount.TryCreate("11773016-11111018", out var a, out _) ? a : null);

        var iban = InApp(new RaskCultureOptions { SupportedCultures = { Culture.DeDE, Culture.HuHU } }, static () => HomeAccount.Create("HU42 1177 3016 1111 1018 0000 0000"));

        Assert.Null(giro);
        Assert.Equal(("HU42117730161111101800000000", Country.DE), (iban.Value, iban.Region));
    }

    [Fact]
    [RestoreCulture]
    public void The_visitors_language_does_not_move_the_region()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

        var account = InApp(new RaskCultureOptions { SupportedCultures = { Culture.HuHU, Culture.DeDE } }, static () => HomeAccount.Create("11773016-11111018"));

        Assert.Equal(Country.HU, account.Region);
    }

    [Fact]
    [RestoreCulture]
    public void A_hungarian_reader_is_refused_in_hungarian_with_an_example_of_the_apps_country()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("hu-HU");

        var said = InApp(new RaskCultureOptions { SupportedCultures = { Culture.HuHU, Culture.En } }, static () => HomeAccount.Check("11773016-11111019").ToList());

        Assert.Equal(["Érvényes bankszámlaszámot adjon meg, pl. HU42 1177 3016 1111 1018 0000 0000."], said);
    }

    [Fact]
    [RestoreCulture]
    public void An_english_reader_of_the_same_app_is_refused_in_english_with_the_same_example()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");

        var said = InApp(new RaskCultureOptions { SupportedCultures = { Culture.HuHU, Culture.En } }, static () => HomeAccount.Check("11773016-11111019").ToList());

        Assert.Equal(["Enter a valid IBAN, e.g. HU42 1177 3016 1111 1018 0000 0000."], said);
    }

    // Runs make with the app's language as options name it, then puts the app's language back.
    private static T InApp<T>(RaskCultureOptions? options, Func<T> make)
    {
        RaskCulture.UseApp(options);
        try
        {
            return make();
        }
        finally
        {
            RaskCulture.UseApp(null);
        }
    }
}
