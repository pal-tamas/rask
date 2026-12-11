using Rask.Core.Phones;

namespace Rask.Core.Tests.Phones;

public sealed class PhoneMetadataTests
{
    [Fact]
    public void Every_example_number_of_every_region_and_kind_is_a_valid_number_of_that_kind()
    {
        var examples = PhoneExample.All();

        var failures = examples.Where(example => !ParsesAsItself(example)).Select(example => example.ToString()).ToList();

        Assert.True(examples.Count > 1000, $"only {examples.Count} examples");
        Assert.Empty(failures);
    }

    [Fact]
    public void Every_example_number_round_trips_through_its_E164_international_and_national_forms()
    {
        var examples = PhoneExample.All();

        var failures = examples.SelectMany(RoundTripFailures).ToList();

        Assert.True(examples.Count > 1000, $"only {examples.Count} examples");
        Assert.Empty(failures);
    }

    [Fact]
    public void Every_region_of_a_shared_calling_code_is_listed_under_it_the_one_it_is_formatted_by_first()
    {
        var (one, seven) = (PhoneMetadata.ForCallingCode(1).Select(r => r.Id).ToList(), PhoneMetadata.ForCallingCode(7).Select(r => r.Id).ToList());

        var (us, ru) = (PhoneMetadata.Main(1)!.Id, PhoneMetadata.Main(7)!.Id);

        Assert.Equal(("US", "RU"), (us, ru));
        Assert.Equal("US", one[0]);
        Assert.Contains("CA", one);
        Assert.Equal("RU,KZ", string.Join(',', seven));
    }

    [Fact]
    public void A_region_is_found_by_its_code_in_any_letter_case_and_an_unknown_one_is_not()
    {
        var known = PhoneMetadata.Region("hu");

        var (unknown, nonGeographic) = (PhoneMetadata.Region("XY"), PhoneMetadata.Region("001"));

        Assert.Equal(("HU", 36, "06"), (known!.Id, known.CallingCode, known.NationalPrefix));
        Assert.Null(unknown);
        Assert.Null(nonGeographic);
    }

    [Fact]
    public void A_region_is_read_once_and_kept()
    {
        var first = PhoneMetadata.Region("AT");

        var again = PhoneMetadata.Region("at");

        Assert.Same(first, again);
    }

    [Fact]
    public void The_metadata_names_the_libphonenumber_release_and_commit_it_was_generated_from()
    {
        var release = PhoneMetadata.Release;

        var commit = PhoneMetadata.Commit;

        Assert.Matches(@"^v\d+\.\d+\.\d+$", release);
        Assert.Matches("^[0-9a-f]{40}$", commit);
    }

    [Fact]
    public void A_region_gives_its_example_of_a_kind_and_none_of_a_kind_it_has_not()
    {
        var hungary = PhoneMetadata.Region("HU")!;

        var (mobile, landline, either, pager) = (hungary.Example(PhoneNumberType.Mobile), hungary.Example(PhoneNumberType.FixedLine),
            hungary.Example(PhoneNumberType.FixedLineOrMobile), hungary.Example(PhoneNumberType.Pager));

        Assert.Equal(("201234567", "12345678", "12345678"), (mobile, landline, either));
        Assert.Null(pager);
    }

    [Fact]
    public void A_calling_code_there_is_not_has_no_regions_and_no_main_one()
    {
        var code = 999;

        var (known, main, regions) = (PhoneMetadata.IsCallingCode(code), PhoneMetadata.Main(code), PhoneMetadata.ForCallingCode(code).ToList());

        Assert.False(known);
        Assert.Null(main);
        Assert.Empty(regions);
        Assert.True(PhoneMetadata.IsCallingCode(36));
    }

    [Fact]
    public void An_unknown_kind_has_no_example_and_no_number_is_of_it()
    {
        var hungary = PhoneMetadata.Region("HU")!;

        var (example, kind) = (hungary.Example(PhoneNumberType.Unknown), hungary.TypeOf("123"));

        Assert.Null(example);
        Assert.Equal(PhoneNumberType.Unknown, kind);
    }

    [Fact]
    public void Every_region_and_calling_code_of_none_is_in_the_metadata()
    {
        var all = PhoneMetadata.All().ToList();

        var (regions, nonGeographic) = (all.Count(r => !string.Equals(r.Id, "001", StringComparison.Ordinal)), all.Count(r => string.Equals(r.Id, "001", StringComparison.Ordinal)));

        Assert.True(regions >= 240, $"only {regions} regions");
        Assert.True(nonGeographic >= 5, $"only {nonGeographic} calling codes of no region");
        Assert.Equal(all.Count, all.Select(r => r.Id + r.CallingCode).Distinct(StringComparer.Ordinal).Count());
    }

    private static bool ParsesAsItself(PhoneExample example)
    {
        var parsed = PhoneNumber.TryParse(example.Typed, example.Home, out var number, out _);
        return parsed
               && number!.CallingCode == example.Region.CallingCode
               && string.Equals(number.NationalNumber, example.NationalNumber, StringComparison.Ordinal)
               && example.IsKind(number.Type)
               && example.IsKind(example.Region.TypeOf(example.NationalNumber))
               && PhoneMetadata.ForCallingCode(number.CallingCode).Any(region => string.Equals(region.Id, number.Region, StringComparison.Ordinal));
    }

    private static IEnumerable<string> RoundTripFailures(PhoneExample example)
    {
        if (!PhoneNumber.TryParse(example.Typed, example.Home, out var number, out var refusal))
        {
            yield return $"{example}: refused ({refusal})";
            yield break;
        }

        var forms = new List<(string Form, string Text, string Home)> { ("E.164", number.E164, "HU"), ("international", number.International, "HU") };
        if (example.IsGeographic)
        {
            forms.Add(("national", number.National, example.Home));
        }

        foreach (var (form, text, home) in forms)
        {
            if (!PhoneNumber.TryParse(text, home, out var again, out var why) || again != number)
            {
                yield return $"{example}: {form} \"{text}\" reads back as {again?.E164 ?? why.ToString()}";
            }
        }
    }
}
