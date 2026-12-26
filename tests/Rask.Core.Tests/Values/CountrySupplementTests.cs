using System.Globalization;
using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>
///     The countries Rask carries that CLDR does not name — XI, Northern Ireland in the EU VAT area — declared in
///     <c>scripts/upstream/cldr-money.supplement.json</c> and written by the CLDR follower beside CLDR's own.
/// </summary>
public sealed class CountrySupplementTests
{
    private static readonly string Root = RepositoryRoot();

    [Theory]
    [InlineData("XI")]
    [InlineData("xi")]
    [InlineData(" Xi ")]
    public void XI_is_read_like_any_other_code_in_any_letter_case(string read)
    {
        var text = read;

        var country = Country.Of(text);

        Assert.Same(Country.XI, country);
        Assert.Equal("XI", country.Code);
        Assert.True(Country.TryParse(text, CultureInfo.InvariantCulture, out var parsed));
        Assert.Same(Country.XI, parsed);
    }

    [Fact]
    public void XI_round_trips_through_its_code_and_is_a_country_of_its_own_beside_GB()
    {
        var northernIreland = Country.XI;

        var written = northernIreland.ToString();

        Assert.Equal("XI", written);
        Assert.Same(northernIreland, Country.Parse(written, null));
        Assert.Contains(northernIreland, Country.SupportedValues);
        Assert.NotEqual(Country.GB, northernIreland);
        Assert.NotEqual(Country.GB.GetHashCode(), northernIreland.GetHashCode());
        Assert.Equal(2, new HashSet<Country> { Country.GB, Country.XI, Country.Of("xi") }.Count);
    }

    [Fact]
    public void XI_pays_in_what_the_United_Kingdom_pays_in()
    {
        var day = new DateOnly(2026, 12, 22);

        var paid = Country.XI.CurrencyOn(day);

        Assert.Equal(Currency.GBP, paid);
        Assert.Equal(Country.GB.CurrencyOn(day), paid);
        Assert.Equal(Country.GB.CurrencyOn(new DateOnly(1900, 1, 1)), Country.XI.CurrencyOn(new DateOnly(1900, 1, 1)));
    }

    [Theory]
    [InlineData("en-US", "Northern Ireland", "United Kingdom")]
    [InlineData("en-GB", "Northern Ireland", "United Kingdom")]
    [InlineData("hu-HU", "Észak-Írország", "Egyesült Királyság")]
    [InlineData("de-AT", "Nordirland", "Vereinigtes Königreich")]
    [InlineData("ja", "北アイルランド", "イギリス")]
    public void XI_is_named_in_the_visitors_language_and_GB_keeps_its_own_name(string culture, string northernIreland, string unitedKingdom)
    {
        var language = CultureInfo.GetCultureInfo(culture);

        var name = Country.XI.DisplayName(language);

        Assert.Equal(northernIreland, name);
        Assert.Equal(unitedKingdom, Country.GB.DisplayName(language));
    }

    [Fact]
    public void XI_in_a_language_the_app_ships_no_data_for_is_refused_like_any_country()
    {
        // A CLDR read in a language the app carries no data for throws, naming how to carry it, rather than write a
        // bare code: XI is no exception.
        var finnish = CultureInfo.GetCultureInfo("fi-FI");

        var refused = Assert.Throws<InvalidOperationException>(() => Country.XI.DisplayName(finnish));

        Assert.Contains("\"fi-FI\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_country_the_supplement_declares_is_a_country_with_its_names_in_every_language_file()
    {
        using var supplement = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "scripts", "upstream", "cldr-money.supplement.json")));

        var missing = new List<string>();
        foreach (var declared in supplement.RootElement.GetProperty("countries").EnumerateObject())
        {
            if (!Country.TryOf(declared.Name, out _))
            {
                missing.Add($"{declared.Name}: no Country member");
            }

            missing.AddRange(NamesNotWritten(declared.Name, declared.Value));
        }

        Assert.Empty(missing);
        Assert.True(supplement.RootElement.GetProperty("countries").TryGetProperty("XI", out var xi));
        Assert.True(xi.GetProperty("names").EnumerateObject().Count() > 100, "XI is named in too few languages");
    }

    // Each name the supplement gives a code that the committed per-language file does not hold, and each locale it
    // leaves unnamed that holds one anyway: what a regeneration that dropped the supplement would leave.
    private static IEnumerable<string> NamesNotWritten(string code, JsonElement declared)
    {
        foreach (var named in declared.GetProperty("names").EnumerateObject())
        {
            var written = CountryNameIn(named.Name, code);
            var expected = named.Value[0].GetString();
            if (!string.Equals(written, expected, StringComparison.Ordinal))
            {
                yield return $"{code} in {named.Name}: {written ?? "none"}, not {expected}";
            }
        }

        foreach (var unnamed in declared.GetProperty("unnamed").EnumerateArray())
        {
            if (CountryNameIn(unnamed.GetString()!, code) is { } written)
            {
                yield return $"{code} in {unnamed.GetString()}: {written}, though the supplement leaves it unnamed";
            }
        }
    }

    private static string? CountryNameIn(string locale, string code)
    {
        var language = locale.Split('-')[0];
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "src", "Rask.Core", "build", "cldr", $"{language}.json")));
        return file.RootElement.GetProperty("locales").TryGetProperty(locale, out var entry)
               && entry.TryGetProperty("countries", out var countries)
               && countries.TryGetProperty(code, out var name)
            ? name.GetString()
            : null;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Rask.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
