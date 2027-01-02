using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A partner's tax number: a Hungarian one unless it says otherwise.</summary>
public sealed partial record PartnerTaxNumber(string Value) : TaxNumber(Value, Region: "HU");

/// <summary>An Austrian firm's UID.</summary>
public sealed partial record AustrianTaxNumber(string Value) : TaxNumber(Value, Region: "AT");

/// <summary>A Greek firm's ΑΦΜ: ISO's GR, VIES's EL.</summary>
public sealed partial record GreekTaxNumber(string Value) : TaxNumber(Value, Region: "GR");

/// <summary>A tax number a private customer leaves empty.</summary>
public sealed partial record CustomerTaxNumber(string Value) : TaxNumber(Value, Region: "HU", Required: false);

/// <summary>A tax number that says its own words when it is none.</summary>
public sealed partial record WordedTaxNumber(string Value) : TaxNumber(Value, Region: "HU", Message: "Ez nem adószám.");

/// <summary>A region written in small letters.</summary>
public sealed partial record SmallRegionTaxNumber(string Value) : TaxNumber(Value, Region: "hu");

/// <summary>A Northern Irish firm's VAT number: XI, in the EU VAT area under the Windsor Framework.</summary>
public sealed partial record NorthernIrishTaxNumber(string Value) : TaxNumber(Value, Region: "XI");

/// <summary>A British region: outside the EU VAT area, a declaration that cannot be.</summary>
public sealed partial record BritishTaxNumber(string Value) : TaxNumber(Value, Region: "GB");

/// <summary>A region outside the EU: a declaration that cannot be.</summary>
public sealed partial record AmericanTaxNumber(string Value) : TaxNumber(Value, Region: "US");

/// <summary>A tax number a spreadsheet writes with quotes round it, tidied before it is compacted.</summary>
public sealed partial record QuotedTaxNumber(string Value) : TaxNumber(Value, Region: "HU")
{
    protected override string Normalize(string text) => text.Replace("'", "");
}

// An EU-27 tax number is kept as its country and its full national number, compacted, and checked as its country
// issues it (stdnum-js's rules; Hungary's adószám with its ÁFA code and directorate). These go through Create,
// TryCreate, CreateOptional, JSON and Format — what an app reaches.
public sealed class TaxNumberTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Theory]
    [MemberData(nameof(StdnumVectors.All), MemberType = typeof(StdnumVectors))]
    public void Every_eu_tax_number_from_stdnum_js_is_kept_or_refused_as_stdnum_js_says(string country, string typed, string? kept)
    {
        _ = country;

        var accepted = PartnerTaxNumber.TryCreate(typed, out var number, out _);

        Assert.Equal(kept is not null, accepted);
        Assert.Equal(kept, number?.Value);
    }

    [Theory]
    [InlineData("12345676-2-41", "HU12345676241")]
    [InlineData("12345676241", "HU12345676241")]
    [InlineData("HU12345676241", "HU12345676241")]
    [InlineData(" hu 12345676 - 2 - 41 ", "HU12345676241")]
    [InlineData("12345676\u20132\u201341", "HU12345676241")]
    [InlineData("12345676\u00A02\u202F41", "HU12345676241")]
    [InlineData("12345676", "HU12345676")]
    [InlineData("HU12345676", "HU12345676")]
    [InlineData("HU-12345676", "HU12345676")]
    [InlineData("hu12345676", "HU12345676")]
    public void A_hungarian_tax_number_is_kept_with_its_country_and_all_the_digits_it_was_given(string typed, string kept)
    {
        var number = PartnerTaxNumber.Create(typed);

        Assert.Equal(kept, number.Value);
        Assert.Equal(kept, number.ToString());
    }

    [Fact]
    public void A_full_hungarian_tax_number_is_read_in_each_of_its_forms()
    {
        var number = PartnerTaxNumber.Create("12345676-2-41");

        var forms = (number.Country, number.National, number.Domestic, number.Community, number.Region);

        Assert.Equal((Country.HU, "12345676241", "12345676-2-41", "HU12345676", Country.HU), forms);
    }

    [Fact]
    public void A_torzsszam_alone_is_read_as_its_eight_digits_in_every_form()
    {
        var number = PartnerTaxNumber.Create("HU12345676");

        var forms = (number.Country, number.National, number.Domestic, number.Community);

        Assert.Equal((Country.HU, "12345676", "12345676", "HU12345676"), forms);
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("12345677-2-41")]
    [InlineData("HU12345675")]
    [InlineData("00000001")]
    public void A_hungarian_tax_number_whose_torzsszam_check_digit_is_wrong_is_refused(string typed)
    {
        var accepted = PartnerTaxNumber.TryCreate(typed, out var number, out var problems);

        Assert.False(accepted);
        Assert.Null(number);
        Assert.Equal(["Enter a valid tax number, e.g. 12345676-2-41."], GeneratedValueRules.Messages(problems));
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("2", true)]
    [InlineData("3", true)]
    [InlineData("4", true)]
    [InlineData("5", true)]
    [InlineData("6", false)]
    [InlineData("9", false)]
    public void A_full_hungarian_tax_number_has_an_afa_code_from_1_to_5(string code, bool accepted)
    {
        var typed = "12345676-" + code + "-41";

        var made = PartnerTaxNumber.TryCreate(typed, out var number, out _);

        Assert.Equal(accepted, made);
        Assert.Equal(accepted ? "HU12345676" + code + "41" : null, number?.Value);
    }

    [Theory]
    [InlineData("00", false)]
    [InlineData("01", false)]
    [InlineData("02", true)]
    [InlineData("13", true)]
    [InlineData("20", true)]
    [InlineData("21", false)]
    [InlineData("22", true)]
    [InlineData("23", true)]
    [InlineData("33", true)]
    [InlineData("40", true)]
    [InlineData("41", true)]
    [InlineData("42", true)]
    [InlineData("43", true)]
    [InlineData("44", true)]
    [InlineData("45", false)]
    [InlineData("50", false)]
    [InlineData("51", true)]
    [InlineData("52", false)]
    [InlineData("99", false)]
    public void A_full_hungarian_tax_number_names_a_tax_directorate_that_is(string county, bool accepted)
    {
        var typed = "12345676-2-" + county;

        var made = PartnerTaxNumber.TryCreate(typed, out _, out _);

        Assert.Equal(accepted, made);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("123456760")]
    [InlineData("1234567624")]
    [InlineData("123456762411")]
    [InlineData("12345676-2-4")]
    [InlineData("1234567A")]
    [InlineData("HU")]
    [InlineData("-")]
    [InlineData("HU 12345676 X")]
    public void A_hungarian_tax_number_of_another_length_or_with_letters_in_it_is_refused(string typed)
    {
        var accepted = PartnerTaxNumber.TryCreate(typed, out var number, out _);

        Assert.False(accepted);
        Assert.Null(number);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_required_tax_number_left_empty_is_told_it_is_required(string typed)
    {
        var accepted = PartnerTaxNumber.TryCreate(typed, out _, out var problems);

        Assert.False(accepted);
        Assert.Equal(["This field is required."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_tax_number_that_need_not_be_given_is_empty_in_every_form_when_it_is_not()
    {
        var empty = CustomerTaxNumber.Create("  ");

        var optional = CustomerTaxNumber.CreateOptional("");

        Assert.Equal(("", "", "", ""), (empty.Value, empty.National, empty.Domestic, empty.Community));
        Assert.Null(optional);
        Assert.False(CustomerTaxNumber.TryCreate("12345678", out _, out _));
    }

    [Fact]
    public void A_refusal_says_the_records_own_words_when_it_declares_them()
    {
        var accepted = WordedTaxNumber.TryCreate("12345678", out _, out var problems);

        Assert.False(accepted);
        Assert.Equal(["Ez nem adószám."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_refusal_is_shown_under_the_field_it_was_made_for()
    {
        var refused = Assert.ThrowsAny<UnprocessableContent>(() => PartnerTaxNumber.Create("12345678", "TaxNumber"));

        Assert.Equal(["TaxNumber"], refused.Failures.SelectMany(f => f.Fields));
    }

    [Fact]
    public void A_number_typed_without_a_prefix_is_of_the_region_it_is_declared_with()
    {
        var austrian = AustrianTaxNumber.Create("U 135 856 27");

        var greek = GreekTaxNumber.Create("23456780");

        Assert.Equal(("ATU13585627", Country.AT, "U13585627", "ATU13585627"), (austrian.Value, austrian.Country, austrian.Domestic, austrian.Community));
        Assert.Equal(("GR023456780", Country.GR, "EL023456780"), (greek.Value, greek.Country, greek.Community));
    }

    [Fact]
    public void A_number_with_another_member_states_prefix_is_of_that_country()
    {
        var austrian = PartnerTaxNumber.Create("ATU13585627");

        var greek = PartnerTaxNumber.Create("EL 094259216");

        Assert.Equal(("ATU13585627", Country.AT, Country.HU, "ATU13585627"), (austrian.Value, austrian.Country, austrian.Region, austrian.Community));
        Assert.Equal(("GR094259216", Country.GR, "EL094259216"), (greek.Value, greek.Country, greek.Community));
    }

    [Theory]
    [InlineData("CHE-113.869.137")]
    [InlineData("GB980780684")]
    [InlineData("GB434031494")]
    [InlineData("GB 340 8043 29")]
    [InlineData("GBGD100")]
    [InlineData("US123456789")]
    [InlineData("XX12345676")]
    public void A_number_of_a_country_outside_the_eu_is_refused(string typed)
    {
        var accepted = PartnerTaxNumber.TryCreate(typed, out _, out _);

        Assert.False(accepted);
    }

    [Fact]
    public void A_region_without_a_prefix_in_the_number_refuses_a_number_only_another_country_issues()
    {
        var austrianAsHungarian = PartnerTaxNumber.TryCreate("U13585627", out _, out _);

        var hungarianAsAustrian = AustrianTaxNumber.TryCreate("12345676", out _, out var problems);

        Assert.False(austrianAsHungarian);
        Assert.False(hungarianAsAustrian);
        Assert.Equal(["Enter a valid tax number, e.g. U13585627."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_region_in_small_letters_is_the_same_region()
    {
        var number = SmallRegionTaxNumber.Create("12345676");

        var region = number.Region;

        Assert.Equal(("HU12345676", Country.HU), (number.Value, region));
    }

    [Fact]
    public void A_region_outside_the_eu_is_refused_as_the_value_is_made()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => AmericanTaxNumber.Create("12345676"));

        Assert.Contains("EU-27", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_kept_number_made_again_is_the_same_number()
    {
        var first = PartnerTaxNumber.Create("12345676-2-41");

        var again = PartnerTaxNumber.Create(first.Value);

        Assert.Equal(first, again);
        Assert.Equal(PartnerTaxNumber.Create("HU 12345676 2 41"), first);
        Assert.NotEqual(PartnerTaxNumber.Create("12345676"), first);
    }

    [Fact]
    public void A_record_that_tidies_its_text_is_tidied_before_it_is_compacted()
    {
        var number = QuotedTaxNumber.Create("'12345676-2-41'");

        var value = number.Value;

        Assert.Equal("HU12345676241", value);
    }

    [Fact]
    public void A_tax_number_is_compacted_as_it_is_read_from_json_and_written_as_it_is_kept()
    {
        var read = JsonSerializer.Deserialize<PartnerTaxNumber>("\"12345676-2-41\"", Web);

        var written = JsonSerializer.Serialize(read, Web);

        Assert.Equal("HU12345676241", read!.Value);
        Assert.Equal("\"HU12345676241\"", written);
    }

    [Fact]
    public void A_reader_sees_a_number_of_the_region_as_its_country_writes_it_and_a_foreign_one_in_its_community_form()
    {
        var own = PartnerTaxNumber.Create("HU12345676241");
        var foreign = PartnerTaxNumber.Create("EL094259216");

        var shown = (Format.TaxNumber(own), Format.Value(own), Format.TaxNumber(foreign), Format.Value(foreign));

        Assert.Equal(("12345676-2-41", "12345676-2-41", "EL094259216", "EL094259216"), shown);
    }

    [Fact]
    public void A_tax_number_tells_its_field_to_show_capitals_and_sets_no_length_for_what_is_typed()
    {
        var field = PartnerTaxNumber.__Field;

        var shape = (field.Upper, field.MaxLength);

        Assert.Equal((true, (int?)null), shape);
    }

    [Theory]
    [InlineData("XI434031494", "XI434031494")]
    [InlineData("XI 434 0314 94", "XI434031494")]
    [InlineData("xi-434.0314.94", "XI434031494")]
    [InlineData("XI980780684", "XI980780684")]
    [InlineData("XI340804329", "XI340804329")]
    [InlineData("XI 346 2700 13", "XI346270013")]
    [InlineData("XI949050062", "XI949050062")]
    [InlineData("XI434031494001", "XI434031494001")]
    [InlineData("XI 434 0314 94 999", "XI434031494999")]
    [InlineData("XIGD000", "XIGD000")]
    [InlineData("XI GD 499", "XIGD499")]
    [InlineData("xiha500", "XIHA500")]
    [InlineData("XI-HA-999", "XIHA999")]
    public void A_northern_irish_vat_number_is_kept_with_its_xi_prefix(string typed, string kept)
    {
        var number = PartnerTaxNumber.Create(typed);

        var forms = (number.Value, number.Country, number.Community);

        Assert.Equal((kept, Country.XI, kept), forms);
    }

    [Theory]
    [InlineData("XI434031495")]
    [InlineData("XI802311781")]
    [InlineData("XI434031394")]
    [InlineData("XI050000062")]
    [InlineData("XI050000007")]
    [InlineData("XI949050020")]
    [InlineData("XI000000000")]
    public void A_northern_irish_number_whose_check_digits_fail_both_mod_97_and_mod_9755_in_their_range_is_refused(string typed)
    {
        var accepted = PartnerTaxNumber.TryCreate(typed, out var number, out _);

        Assert.False(accepted);
        Assert.Null(number);
    }

    [Theory]
    [InlineData("XI43403149")]
    [InlineData("XI4340314940")]
    [InlineData("XI43403149400")]
    [InlineData("XI4340314940010")]
    [InlineData("XI434031494000")]
    [InlineData("XIGD10")]
    [InlineData("XIGD1000")]
    [InlineData("XIGD500")]
    [InlineData("XIHA499")]
    [InlineData("XIGA100")]
    [InlineData("XIGD1A0")]
    [InlineData("XI")]
    public void A_northern_irish_number_of_another_length_or_form_is_refused(string typed)
    {
        var accepted = PartnerTaxNumber.TryCreate(typed, out var number, out _);

        Assert.False(accepted);
        Assert.Null(number);
    }

    [Fact]
    public void A_number_typed_without_a_prefix_is_northern_irish_when_its_region_is_xi()
    {
        var number = NorthernIrishTaxNumber.Create("434 0314 94");
        var department = NorthernIrishTaxNumber.Create("gd 100");

        var forms = (number.Value, number.Country, number.National, number.Domestic, number.Community, number.Region);

        Assert.Equal(("XI434031494", Country.XI, "434031494", "434031494", "XI434031494", Country.XI), forms);
        Assert.Equal(("XIGD100", Country.XI, "GD100"), (department.Value, department.Country, department.National));
        Assert.Equal("XIGD100", NorthernIrishTaxNumber.Create(department.Value).Value);
    }

    [Fact]
    public void A_northern_irish_region_refuses_a_british_number_and_shows_its_own_example()
    {
        var accepted = NorthernIrishTaxNumber.TryCreate("GB434031494", out _, out var problems);

        Assert.False(accepted);
        Assert.Equal(["Enter a valid tax number, e.g. 434031494."], GeneratedValueRules.Messages(problems));
    }

    [Fact]
    public void A_british_region_is_refused_as_the_value_is_made()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => BritishTaxNumber.Create("434031494"));

        Assert.Contains("\"XI\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_northern_irish_tax_number_is_compacted_as_it_is_read_from_json_and_written_as_it_is_kept()
    {
        var read = JsonSerializer.Deserialize<PartnerTaxNumber>("\"xi 434 0314 94 001\"", Web);

        var written = JsonSerializer.Serialize(read, Web);

        Assert.Equal("XI434031494001", read!.Value);
        Assert.Equal("\"XI434031494001\"", written);
    }

    [Fact]
    public void A_reader_sees_a_northern_irish_number_in_its_community_form_abroad_and_its_own_form_at_home()
    {
        var abroad = PartnerTaxNumber.Create("XI434031494");
        var home = NorthernIrishTaxNumber.Create("XI434031494");

        var shown = (Format.TaxNumber(abroad), Format.TaxNumber(home));

        Assert.Equal(("XI434031494", "434031494"), shown);
    }
}
