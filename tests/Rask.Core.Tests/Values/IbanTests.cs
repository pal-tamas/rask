using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A partner's bank account: Hungarian GIRO numbers read as well as IBANs.</summary>
public sealed partial record PartnerAccount(string Value) : Iban(Value, Region: "HU");

/// <summary>A German firm's account: only IBANs, Germany having no domestic form read here.</summary>
public sealed partial record GermanAccount(string Value) : Iban(Value, Region: "DE");

/// <summary>An account a private customer may leave empty.</summary>
public sealed partial record CustomerAccount(string Value) : Iban(Value, Region: "HU", Required: false);

/// <summary>An account that says its own words when it is none.</summary>
public sealed partial record WordedAccount(string Value) : Iban(Value, Region: "HU", Message: "Ez nem számlaszám.");

/// <summary>A region written in small letters.</summary>
public sealed partial record SmallRegionAccount(string Value) : Iban(Value, Region: "hu");

/// <summary>A region that is no country: a declaration that cannot be.</summary>
public sealed partial record NowhereAccount(string Value) : Iban(Value, Region: "ZZ");

/// <summary>A region the IBAN Registry names no IBAN of: only IBANs, and an example of another country's.</summary>
public sealed partial record AmericanAccount(string Value) : Iban(Value, Region: "US");

// An IBAN is kept in its electronic form once its country's form (SWIFT's IBAN Registry) and its check digits hold; a
// Hungarian GIRO number is read as its IBAN. These go through Create, TryCreate, CreateOptional, JSON and Format — what
// an app reaches.
public sealed class IbanTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Theory]
    [MemberData(nameof(IbanRegistryExamples.All), MemberType = typeof(IbanRegistryExamples))]
    public void Every_countrys_example_from_the_registry_is_kept_in_its_electronic_form(string country, string electronic, string print)
    {
        var typed = GermanAccount.Create(electronic);
        var printed = GermanAccount.Create(print);

        Assert.Equal(electronic, typed.Value);
        Assert.Equal(electronic, printed.Value);
        Assert.Equal(country, typed.Country?.Code);
        Assert.Equal(electronic[4..], typed.Bban);
    }

    [Theory]
    [MemberData(nameof(IbanRegistryExamples.All), MemberType = typeof(IbanRegistryExamples))]
    public void Every_countrys_example_is_shown_in_groups_of_four(string country, string electronic, string print)
    {
        var account = GermanAccount.Create(electronic);

        var grouped = account.Grouped;

        Assert.Equal(string.Join(' ', electronic.Chunk(4).Select(static g => new string(g))), grouped);
        Assert.Equal(print.Replace(" ", "", StringComparison.Ordinal), grouped.Replace(" ", "", StringComparison.Ordinal));
        Assert.Equal(grouped, Format.Iban(account));
        Assert.Equal(grouped, Format.Value(account));
        Assert.StartsWith(country, grouped, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(IbanRegistryExamples.All), MemberType = typeof(IbanRegistryExamples))]
    public void Every_countrys_example_with_a_check_digit_changed_is_refused(string country, string electronic, string print)
    {
        var check = int.Parse(electronic.AsSpan(2, 2), System.Globalization.CultureInfo.InvariantCulture);
        var wrong = country + ((check % 97) + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + electronic[4..];

        var made = GermanAccount.TryCreate(wrong, out _, out var problems);

        Assert.False(made);
        Assert.NotEmpty(problems);
        Assert.NotEqual(print, wrong);
    }

    [Theory]
    [MemberData(nameof(IbanRegistryExamples.All), MemberType = typeof(IbanRegistryExamples))]
    public void Every_countrys_example_a_character_too_long_or_too_short_is_refused(string country, string electronic, string print)
    {
        var longer = GermanAccount.TryCreate(electronic + "0", out _, out _);
        var shorter = GermanAccount.TryCreate(electronic[..^1], out _, out _);

        Assert.False(longer, $"{country}: {print} with a 0 more");
        Assert.False(shorter, $"{country}: {print} with its last character gone");
    }

    [Theory]
    [InlineData("de89 3704 0044 0532 0130 00", "DE89370400440532013000")]
    [InlineData("IBAN DE89 3704 0044 0532 0130 00", "DE89370400440532013000")]
    [InlineData("  DE89-3704-0044-0532-0130-00  ", "DE89370400440532013000")]
    [InlineData("DE89\u00A03704\u202F0044\t0532 0130 00", "DE89370400440532013000")]
    [InlineData("HU42 1177 3016 1111 1018 0000 0000", "HU42117730161111101800000000")]
    [InlineData("gb29nwbk60161331926819", "GB29NWBK60161331926819")]
    public void An_iban_is_kept_in_capitals_without_its_spaces(string typed, string kept)
    {
        var account = PartnerAccount.Create(typed);

        var value = account.Value;

        Assert.Equal(kept, value);
    }

    [Theory]
    [InlineData("11773016-11111018", "HU42117730161111101800000000")]
    [InlineData("1177301611111018", "HU42117730161111101800000000")]
    [InlineData("11773016-11111018-00000000", "HU42117730161111101800000000")]
    [InlineData("12345676-12345676-12345676", "HU41123456761234567612345676")]
    [InlineData("12345676 12345676", "HU68123456761234567600000000")]
    [InlineData("12345676\u201312345676", "HU68123456761234567600000000")]
    public void A_hungarian_giro_number_is_kept_as_its_iban(string typed, string kept)
    {
        var account = PartnerAccount.Create(typed);

        var again = PartnerAccount.Create(account.Value);

        Assert.Equal(kept, account.Value);
        Assert.Equal(account, again);
    }

    [Theory]
    [InlineData("11773016-11111018", "11773016-11111018")]
    [InlineData("HU42117730161111101800000000", "11773016-11111018")]
    [InlineData("12345676-12345676-12345676", "12345676-12345676-12345676")]
    public void A_hungarian_account_is_written_as_its_giro_number(string typed, string domestic)
    {
        var account = PartnerAccount.Create(typed);

        var forms = (account.Domestic, account.Bank, account.Branch, account.Country, account.Region);

        Assert.Equal((domestic, typed.StartsWith("1234", StringComparison.Ordinal) ? "123" : "117",
            typed.StartsWith("1234", StringComparison.Ordinal) ? "4567" : "7301", Country.HU, Country.HU), forms);
    }

    [Fact]
    public void A_reader_sees_an_account_of_the_region_in_its_giro_form_and_a_foreign_one_in_groups_of_four()
    {
        var own = PartnerAccount.Create("HU42117730161111101800000000");
        var foreign = PartnerAccount.Create("DE89370400440532013000");
        var hungarianInGermany = GermanAccount.Create("HU42117730161111101800000000");
        var germanInGermany = GermanAccount.Create("DE89370400440532013000");

        var shown = (Format.Value(own), Format.Iban(own), Format.Value(foreign), Format.Iban(foreign),
            Format.Value(hungarianInGermany), Format.Value(germanInGermany));

        Assert.Equal(
            ("11773016-11111018", "HU42 1177 3016 1111 1018 0000 0000", "DE89 3704 0044 0532 0130 00", "DE89 3704 0044 0532 0130 00",
                "HU42 1177 3016 1111 1018 0000 0000", "DE89 3704 0044 0532 0130 00"),
            shown);
    }

    [Fact]
    public void An_empty_account_is_shown_as_nothing()
    {
        var account = CustomerAccount.Create("");

        var shown = (Format.Value(account), Format.Iban(account));

        Assert.Equal(("", ""), shown);
    }

    [Fact]
    public void A_foreign_account_is_written_as_its_bban_with_the_bank_and_branch_the_registry_places()
    {
        var british = PartnerAccount.Create("GB29NWBK60161331926819");
        var austrian = PartnerAccount.Create("AT611904300234573201");

        var forms = (british.Domestic, british.Bank, british.Branch, austrian.Bank, austrian.Branch);

        Assert.Equal(("NWBK60161331926819", "NWBK", "601613", "19043", ""), forms);
    }

    [Theory]
    [InlineData("12345678-12345676")]
    [InlineData("12345676-12345678")]
    [InlineData("12345676-12345676-12345678")]
    [InlineData("1234567612345")]
    [InlineData("12345676123456760")]
    [InlineData("1234567612345676123456760")]
    [InlineData("HU42117730161111101800000001")]
    [InlineData("HU43117730161111101800000000")]
    public void A_hungarian_account_whose_giro_check_digits_or_length_do_not_hold_is_refused(string typed)
    {
        var made = PartnerAccount.TryCreate(typed, out _, out var problems);

        Assert.False(made);
        Assert.Equal(["Enter a valid IBAN, e.g. HU42 1177 3016 1111 1018 0000 0000."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_hungarian_iban_that_holds_by_modulo_97_but_not_by_its_giro_check_digits_is_refused()
    {
        // 11773017… breaks the GIRO check of the first eight digits; the IBAN check digits are made to hold all the same.
        const string bban = "117730171111101800000000";
        var check = 98 - (int)(System.Numerics.BigInteger.Parse(
            bban + "1730" + "00", System.Globalization.CultureInfo.InvariantCulture) % 97);
        var iban = "HU" + check.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + bban;

        var asGerman = GermanAccount.TryCreate(iban, out _, out _);

        Assert.False(asGerman);
    }

    [Fact]
    public void A_giro_number_outside_hungary_is_no_account()
    {
        var made = GermanAccount.TryCreate("11773016-11111018", out _, out var problems);

        Assert.False(made);
        Assert.Equal(["Enter a valid IBAN, e.g. DE89 3704 0044 0532 0130 00."], GeneratedValueRules.Messages(problems));
    }

    [Theory]
    [InlineData("XX89370400440532013000")]
    [InlineData("US89370400440532013000")]
    [InlineData("DEAB370400440532013000")]
    [InlineData("DE8937040044053201300A")]
    [InlineData("GB29NWBK6016133192681A")]
    [InlineData("GB29NWB160161331926819")]
    [InlineData("DE")]
    [InlineData("D")]
    [InlineData("IBAN")]
    [InlineData("DE89 3704 0044 0532 0130 00 extra")]
    [InlineData("DE89.3704.0044.0532.0130.00")]
    [InlineData("IBAN1177301611111018")]
    [InlineData("1177301611111O18")]
    [InlineData("11773016-1111101A-00000000")]
    public void Text_that_is_no_iban_of_a_registry_country_is_refused(string typed)
    {
        var made = PartnerAccount.TryCreate(typed, out var account, out _);

        Assert.False(made);
        Assert.Null(account);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_required_account_left_empty_is_told_it_is_required(string typed)
    {
        var made = PartnerAccount.TryCreate(typed, out _, out var problems);

        Assert.False(made);
        Assert.Equal(["This field is required."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void An_account_that_need_not_be_given_is_empty_in_every_form_when_it_is_not()
    {
        var account = CustomerAccount.Create("");

        var forms = (account.Value, account.Bban, account.Bank, account.Branch, account.Domestic, account.Grouped, account.Country);

        Assert.Equal(("", "", "", "", "", "", (Country?)null), forms);
    }

    [Fact]
    public void A_refusal_says_the_records_own_words_when_it_declares_them()
    {
        var made = WordedAccount.TryCreate("12345678", out _, out var problems);

        Assert.False(made);
        Assert.Equal(["Ez nem számlaszám."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_refusal_is_shown_under_the_field_it_was_made_for()
    {
        var refused = Assert.ThrowsAny<UnprocessableContent>(() => PartnerAccount.Create("12345678", "Account"));

        Assert.Equal(["Account"], refused.Failures.SelectMany(f => f.Fields));
    }

    [Fact]
    public void A_region_in_small_letters_is_the_same_region()
    {
        var account = SmallRegionAccount.Create("11773016-11111018");

        var forms = (account.Value, account.Region);

        Assert.Equal(("HU42117730161111101800000000", Country.HU), forms);
    }

    [Fact]
    public void A_region_that_is_no_country_is_refused_as_the_value_is_made()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => NowhereAccount.Create("DE89370400440532013000"));

        Assert.Contains("ISO 3166-1", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_region_the_registry_names_no_iban_of_takes_ibans_and_shows_another_countrys_example()
    {
        var made = AmericanAccount.TryCreate("021000021", out _, out var problems);
        var german = AmericanAccount.Create("DE89370400440532013000");

        Assert.False(made);
        Assert.Equal(["Enter a valid IBAN, e.g. DE89 3704 0044 0532 0130 00."], GeneratedValueRules.Messages(problems));
        Assert.Equal(Country.DE, german.Country);
    }

    [Fact]
    public void A_kept_account_made_again_is_the_same_account()
    {
        var first = PartnerAccount.Create("11773016-11111018");

        var again = PartnerAccount.Create(first.Value);

        Assert.Equal(first, again);
        Assert.Equal(PartnerAccount.Create("hu42 1177 3016 1111 1018 0000 0000"), first);
        Assert.NotEqual(PartnerAccount.Create("12345676-12345676"), first);
    }

    [Fact]
    public void An_account_is_kept_as_it_is_read_from_json_and_written_in_its_electronic_form()
    {
        var read = JsonSerializer.Deserialize<PartnerAccount>("\"11773016-11111018\"", Web);

        var written = JsonSerializer.Serialize(read, Web);

        Assert.Equal("HU42117730161111101800000000", read!.Value);
        Assert.Equal("\"HU42117730161111101800000000\"", written);
    }

    [Fact]
    public void An_optional_account_reads_nothing_as_none()
    {
        var none = CustomerAccount.CreateOptional(null);
        var some = CustomerAccount.CreateOptional("11773016-11111018");

        Assert.Null(none);
        Assert.Equal("HU42117730161111101800000000", some?.Value);
    }

    [Fact]
    public void An_account_tells_its_field_to_show_capitals_and_sets_no_length_for_what_is_typed()
    {
        var field = PartnerAccount.__Field;

        var shape = (field.Upper, field.MaxLength);

        Assert.Equal((true, (int?)null), shape);
    }
}
