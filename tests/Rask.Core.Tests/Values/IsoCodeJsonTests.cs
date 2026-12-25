using System.Text.Json;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Tests.Values;

public sealed record JsonPartner(Country Country, Currency? Currency);

public sealed record JsonPrices(Dictionary<Currency, decimal> ByCurrency);

// A Country and a Currency are written and read as their ISO code, as a column stores them.
public sealed class IsoCodeJsonTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void A_country_and_a_currency_are_written_as_their_codes()
    {
        var partner = new JsonPartner(Country.HU, Currency.EUR);

        var written = JsonSerializer.Serialize(partner, Web);

        Assert.Equal("""{"country":"HU","currency":"EUR"}""", written);
    }

    [Fact]
    public void A_country_and_a_currency_are_read_from_their_codes_in_any_letter_case()
    {
        var json = """{"country":"at","currency":null}""";

        var read = JsonSerializer.Deserialize<JsonPartner>(json, Web)!;

        Assert.Same(Country.AT, read.Country);
        Assert.Null(read.Currency);
    }

    [Fact]
    public void Money_holds_its_currency_as_the_code()
    {
        var money = new Money(12.5m, Currency.HUF);

        var written = JsonSerializer.Serialize(money, Web);
        var read = JsonSerializer.Deserialize<Money>(written, Web);

        Assert.Equal("""{"amount":12.5,"currency":"HUF"}""", written);
        Assert.Equal(money, read);
    }

    [Fact]
    public void A_currency_keys_a_dictionary_by_its_code()
    {
        var prices = new JsonPrices(new Dictionary<Currency, decimal> { [Currency.EUR] = 2m });

        var written = JsonSerializer.Serialize(prices, Web);
        var read = JsonSerializer.Deserialize<JsonPrices>(written, Web)!;

        Assert.Equal("""{"byCurrency":{"EUR":2}}""", written);
        Assert.Equal(2m, read.ByCurrency[Currency.EUR]);
    }

    [Fact]
    public void The_object_an_earlier_rask_wrote_is_still_read()
    {
        var json = """{"country":{"Code":"HU"},"currency":{"code":"EUR"}}""";

        var read = JsonSerializer.Deserialize<JsonPartner>(json, Web)!;

        Assert.Same(Country.HU, read.Country);
        Assert.Same(Currency.EUR, read.Currency);
    }

    [Fact]
    public void A_code_there_is_no_value_of_is_refused_under_its_member()
    {
        var read = () => JsonSerializer.Deserialize<JsonPartner>("""{"country":"XY","currency":null}""", Web);

        var refused = Record.Exception(read);

        Assert.IsAssignableFrom<JsonException>(refused);
        Assert.IsType<InvalidCountry>(refused!.InnerException);
        Assert.Equal(["Country"], Assert.Single(Assert.IsAssignableFrom<IFieldFailures>(refused).Failures).Fields);
    }
}
