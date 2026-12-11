using Rask.Core.Phones;

namespace Rask.Core.Tests.Phones;

public sealed class PhoneParseTests
{
    [Theory]
    [InlineData("06 30 123 4567", "+36301234567")]
    [InlineData("06-30/123-4567", "+36301234567")]
    [InlineData("+36 (30) 123-4567", "+36301234567")]
    [InlineData("0036301234567", "+36301234567")]
    [InlineData("301234567", "+36301234567")]
    [InlineData("  06 30\t123.4567 ", "+36301234567")]
    [InlineData("06 1 234 5678", "+3612345678")]
    [InlineData("+43 664 1234567", "+436641234567")]
    public void A_number_typed_in_Hungary_in_any_usual_way_reads_as_its_E164(string typed, string e164)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out var refusal);

        Assert.True(parsed, $"refused: {refusal}");
        Assert.Equal(e164, number!.E164);
    }

    [Theory]
    [InlineData("+36 06 30 123 4567")]
    [InlineData("30 123 456")]
    [InlineData("123")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("06 30 ABC 4567")]
    [InlineData("1-800-FLOWERS")]
    [InlineData("06 30 123 4567 +")]
    [InlineData("06 30 * 123 4567")]
    public void A_text_that_is_no_Hungarian_number_is_refused(string typed)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out var refusal);

        Assert.False(parsed);
        Assert.Null(number);
        Assert.NotEqual(PhoneRefusal.None, refusal);
    }

    [Theory]
    [InlineData("06 30 123 4567 x12")]
    [InlineData("06 30 123 4567 ext. 12")]
    [InlineData("06 30 123 4567 mellék 12")]
    [InlineData("06 30 123 4567#12")]
    [InlineData("+36301234567;ext=12")]
    public void An_extension_is_refused_as_an_extension(string typed)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out _, out var refusal);

        Assert.False(parsed);
        Assert.Equal(PhoneRefusal.Extension, refusal);
    }

    [Theory]
    [InlineData("123", nameof(PhoneRefusal.TooShort))]
    [InlineData("06 30 123 4567 890", nameof(PhoneRefusal.TooLong))]
    [InlineData("30 123 456", nameof(PhoneRefusal.Invalid))]
    [InlineData("+999 123 456", nameof(PhoneRefusal.CountryCode))]
    [InlineData("+0 30 123 4567", nameof(PhoneRefusal.CountryCode))]
    [InlineData("06 30 y 4567", nameof(PhoneRefusal.Invalid))]
    public void Each_refusal_says_why(string typed, string why)
    {
        var text = typed;

        _ = PhoneNumber.TryParse(text, "HU", out _, out var refusal);

        Assert.Equal(Enum.Parse<PhoneRefusal>(why), refusal);
    }

    [Theory]
    [InlineData("+36 30 123 4567", nameof(PhoneNumberType.Mobile))]
    [InlineData("06 1 234 5678", nameof(PhoneNumberType.FixedLine))]
    [InlineData("+36 21 123 4567", nameof(PhoneNumberType.Voip))]
    [InlineData("06 80 123 456", nameof(PhoneNumberType.TollFree))]
    [InlineData("06 90 123 456", nameof(PhoneNumberType.PremiumRate))]
    public void A_Hungarian_number_has_its_kind(string typed, string kind)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out _);

        Assert.True(parsed);
        Assert.Equal((Enum.Parse<PhoneNumberType>(kind), "HU"), (number!.Type, number.Region));
    }

    [Fact]
    public void A_Hungarian_number_is_written_as_E164_international_and_national()
    {
        _ = PhoneNumber.TryParse("06301234567", "HU", out var mobile, out _);
        _ = PhoneNumber.TryParse("+3612345678", "HU", out var budapest, out _);

        var written = (mobile!.E164, mobile.International, mobile.National, budapest!.International, budapest.National);

        Assert.Equal(("+36301234567", "+36 30 123 4567", "06 30 123 4567", "+36 1 234 5678", "(06 1) 234 5678"), written);
    }

    [Theory]
    [InlineData("+1 416 555 0123", "CA")]
    [InlineData("+1 202 555 0123", "US")]
    [InlineData("+1 268 464 1234", "AG")]
    [InlineData("+7 701 123 4567", "KZ")]
    [InlineData("+7 912 345 6789", "RU")]
    public void A_shared_calling_code_is_resolved_to_its_region_by_the_leading_digits(string typed, string region)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out _);

        Assert.True(parsed);
        Assert.Equal(region, number!.Region);
    }

    [Fact]
    public void A_number_of_another_country_is_read_by_its_own_international_prefix_at_home()
    {
        var (us, austria) = ("011 36 30 123 4567", "0664 1234567");

        var (fromUs, inAustria) = (PhoneNumber.TryParse(us, "US", out var a, out _), PhoneNumber.TryParse(austria, "AT", out var b, out _));

        Assert.True(fromUs && inAustria);
        Assert.Equal(("+36301234567", "+436641234567", "0664 1234567"), (a!.E164, b!.E164, b.National));
    }

    [Fact]
    public void A_region_the_metadata_has_not_is_a_bug_not_a_refusal()
    {
        var region = "XY";

        var thrown = Assert.Throws<ArgumentException>(() => PhoneNumber.TryParse("301234567", region, out _, out _));

        Assert.Equal("region", thrown.ParamName);
    }

    [Fact]
    public void A_non_geographic_calling_code_parses_to_the_001_region()
    {
        var freephone = "+800 1234 5678";

        var parsed = PhoneNumber.TryParse(freephone, "HU", out var number, out _);

        Assert.True(parsed);
        Assert.Equal(("001", PhoneNumberType.TollFree, "+800 1234 5678"), (number!.Region, number.Type, number.International));
    }
}
