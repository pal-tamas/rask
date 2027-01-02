using System.Reflection;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>The countries, currencies and cultures, read out of one text table each: a member is the one of its name, by its code and in the list of them all.</summary>
public sealed class ValueTablesTests
{
    [Fact]
    public void Every_country_is_one_by_its_property_by_its_code_and_in_the_list() =>
        OneOfEach(Country.SupportedValues, Country.Of, static country => country.Code, static country => country.Code);

    [Fact]
    public void Every_currency_is_one_by_its_property_by_its_code_and_in_the_list() =>
        OneOfEach(Currency.SupportedValues, Currency.Of, static currency => currency.Code, static currency => currency.Code);

    [Fact]
    public void Every_culture_is_one_by_its_property_by_its_tag_and_in_the_list() =>
        OneOfEach(Culture.SupportedValues, Culture.Of, static culture => culture.Tag, static culture => culture.MemberName);

    [Fact]
    public void A_country_s_currencies_are_read_to_the_day()
    {
        var day = new DateOnly(2002, 2, 28);

        // Spain's peseta and the euro were both legal tender until then, and the newer one is what it paid in.
        Assert.Equal((Currency.EUR, Currency.EUR), (Country.ES.CurrencyOn(day), Country.ES.CurrencyOn(day.AddDays(1))));
        Assert.Equal((Currency.ESP, Currency.EUR), (Country.ES.CurrencyOn(new(1998, 12, 31)), Country.ES.CurrencyOn(new(1999, 1, 1))));
        Assert.Equal((null, Currency.HUF), (Country.HU.CurrencyOn(new(1900, 1, 1)), Country.HU.CurrencyOn(DateOnly.MaxValue)));
        Assert.Null(Country.AQ.CurrencyOn(new(2026, 1, 1)));
    }

    // A country with a first day has a currency on it, and every currency the table names is one.
    [Fact]
    public void Every_country_s_row_of_the_table_is_read()
    {
        var paid = Country.SupportedValues.Where(static country => country.CurrencyOn(new(2020, 1, 1)) is not null).ToList();

        Assert.InRange(paid.Count, 240, 260);
        Assert.All(Country.SupportedValues, static country => Assert.Null(country.CurrencyOn(DateOnly.MinValue)));
    }

    private static void OneOfEach<T>(IEnumerable<T> listed, Func<string, T> of, Func<T, string> code, Func<T, string> member)
        where T : class
    {
        var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Static).Where(static property => property.PropertyType == typeof(T)).ToList();
        var all = listed.ToList();

        Assert.True(properties.Count > 250, $"{properties.Count}");
        Assert.Equal(properties.Count, all.Count);
        foreach (var property in properties)
        {
            var value = (T)property.GetValue(null)!;
            Assert.Equal(property.Name, member(value));
            Assert.Same(value, property.GetValue(null));
            Assert.Same(value, of(code(value)));
            Assert.Same(value, of(code(value).ToLowerInvariant()));
            Assert.Contains(all, known => ReferenceEquals(known, value));
        }
    }
}
