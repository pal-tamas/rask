using Rask.Core.Phones;

namespace Rask.Core.Tests.Phones;

public sealed class PhoneParseEdgeTests
{
    [Theory]
    [InlineData("+36 1 234 567", nameof(PhoneRefusal.TooShort))]
    [InlineData("+36 30 123 45678", nameof(PhoneRefusal.TooLong))]
    [InlineData("0", nameof(PhoneRefusal.TooShort))]
    [InlineData("+1", nameof(PhoneRefusal.TooShort))]
    [InlineData("+7 7", nameof(PhoneRefusal.TooShort))]
    [InlineData("+800 1234 567", nameof(PhoneRefusal.TooShort))]
    [InlineData("+36 123456789012345678", nameof(PhoneRefusal.TooLong))]
    [InlineData("+", nameof(PhoneRefusal.CountryCode))]
    [InlineData("+3", nameof(PhoneRefusal.CountryCode))]
    [InlineData("00 0 36", nameof(PhoneRefusal.TooShort))]
    [InlineData("+1 999 555 0123", nameof(PhoneRefusal.Invalid))]
    public void A_number_at_or_past_the_bounds_of_its_region_is_refused_with_the_bound_it_breaks(string typed, string why)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out var refusal);

        Assert.False(parsed);
        Assert.Null(number);
        Assert.Equal(Enum.Parse<PhoneRefusal>(why), refusal);
    }

    [Fact]
    public void A_text_of_more_digits_than_any_number_is_too_long_before_any_pattern_is_tried()
    {
        var text = "+" + new string('3', 251);

        var parsed = PhoneNumber.TryParse(text, "HU", out _, out var refusal);

        Assert.False(parsed);
        Assert.Equal(PhoneRefusal.TooLong, refusal);
    }

    [Fact]
    public void A_null_text_is_refused_as_no_number()
    {
        string? text = null;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out var refusal);

        Assert.False(parsed);
        Assert.Null(number);
        Assert.Equal(PhoneRefusal.Invalid, refusal);
    }

    [Theory]
    [InlineData("06 30 123 4567 x")]
    [InlineData("x 12")]
    [InlineData("ext 12")]
    [InlineData("06 30 123 4567 ext. 12a")]
    [InlineData("06 30 123 4567 call 12")]
    [InlineData("3+6 30 123 4567")]
    [InlineData("++36 30 123 4567")]
    [InlineData("06 30 123 4567 –")]
    [InlineData("０６３０１２３４５６７")]
    public void A_letter_a_stray_sign_or_an_extension_word_with_no_digits_is_refused_as_no_number(string typed)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out _, out var refusal);

        Assert.False(parsed);
        Assert.Equal(PhoneRefusal.Invalid, refusal);
    }

    [Theory]
    [InlineData("06 30 123 4567 X12")]
    [InlineData("06 30 123 4567 EXT 12")]
    [InlineData("06 30 123 4567 Mellék: 12")]
    [InlineData("06 30 123 4567, 12")]
    public void An_extension_is_recognised_in_any_letter_case_and_after_any_mark(string typed)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out _, out var refusal);

        Assert.False(parsed);
        Assert.Equal(PhoneRefusal.Extension, refusal);
    }

    [Theory]
    [InlineData("36301234567")]
    [InlineData("  + 36 30 123 4567  ")]
    [InlineData("06 30 123 4567")]
    [InlineData("(06) 30.123.4567")]
    public void A_Hungarian_mobile_written_with_its_calling_code_bare_or_any_blank_reads_as_itself(string typed)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, "HU", out var number, out _);

        Assert.True(parsed);
        Assert.Equal("+36301234567", number!.E164);
    }

    [Theory]
    [InlineData("(202) 555-0123", "US", "+12025550123", "+1 202-555-0123", "(202) 555-0123")]
    [InlineData("1 202 555 0123", "US", "+12025550123", "+1 202-555-0123", "(202) 555-0123")]
    [InlineData("+36301234567", "US", "+36301234567", "+36 30 123 4567", "06 30 123 4567")]
    [InlineData("011 54 9 11 1234 5678", "US", "+5491112345678", "+54 9 11 1234-5678", "011 15-1234-5678")]
    [InlineData("0 11 15 1234 5678", "AR", "+5491112345678", "+54 9 11 1234-5678", "011 15-1234-5678")]
    [InlineData("06 1234 5678", "IT", "+390612345678", "+39 06 1234 5678", "06 1234 5678")]
    [InlineData("+39 06 1234 5678", "HU", "+390612345678", "+39 06 1234 5678", "06 1234 5678")]
    public void A_number_is_read_by_its_home_region_s_own_rules_and_written_by_its_own_region_s(
        string typed, string home, string e164, string international, string national)
    {
        var text = typed;

        var parsed = PhoneNumber.TryParse(text, home, out var number, out var refusal);

        Assert.True(parsed, $"refused: {refusal}");
        Assert.Equal((e164, international, national), (number!.E164, number.International, number.National));
    }

    [Fact]
    public void The_region_is_found_in_any_letter_case()
    {
        var region = "hu";

        var parsed = PhoneNumber.TryParse("06 30 123 4567", region, out var number, out _);

        Assert.True(parsed);
        Assert.Equal("HU", number!.Region);
    }

    [Fact]
    public void A_non_geographic_region_is_no_home_to_read_a_national_number_in()
    {
        var region = "001";

        var thrown = Assert.Throws<ArgumentException>(() => PhoneNumber.TryParse("12345678", region, out _, out _));

        Assert.Equal("region", thrown.ParamName);
    }
}
