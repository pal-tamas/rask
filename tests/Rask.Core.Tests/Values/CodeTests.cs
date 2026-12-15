using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A fuel type the app keeps in code: an id with a code of its own, one of them no longer used.</summary>
public sealed partial record CodedFuel : Code
{
    [Display(Name = "Gázolaj")]
    public static readonly CodedFuel Diesel = new(1, "D");

    [Display(Name = "AdBlue")]
    public static readonly CodedFuel AdBlue = new(2, "AB");

    [Retired]
    [Display(Name = "Ólmozott benzin")]
    public static readonly CodedFuel Leaded = new(3, "L");
}

/// <summary>A kind stored as its letter, listed in the order its [Display(Order)] says; one with no name of its own.</summary>
public sealed partial record CodedCorrection : Code<string>
{
    [Display(Name = "Helyesbítés", Order = 2)]
    public static readonly CodedCorrection Correction = new("H");

    [Display(Name = "Önellenőrzés", Order = 1)]
    public static readonly CodedCorrection SelfCheck = new("O");

    public static readonly CodedCorrection Plain = new("I");
}

public sealed record CodedPayment(CodedFuel FuelType, CodedCorrection? Correction);

// A fixed set of values declared in code: its statics are the values, listed, named and read with no reflection; a
// stored value it no longer declares is read as unknown and never breaks a read.
public sealed class CodeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void All_lists_the_values_not_retired_and_Every_lists_them_all_in_their_order()
    {
        var all = CodedFuel.All;

        var every = CodedFuel.Every;

        Assert.Equal([CodedFuel.Diesel, CodedFuel.AdBlue], all);
        Assert.Equal([CodedFuel.Diesel, CodedFuel.AdBlue, CodedFuel.Leaded], every);
    }

    [Fact]
    public void Display_Order_puts_the_values_in_its_order_and_one_with_no_order_after_them()
    {
        var all = CodedCorrection.All;

        var names = all.Select(static c => c.Name);

        Assert.Equal(["Önellenőrzés", "Helyesbítés", "I"], names);
    }

    [Fact]
    public void A_value_says_its_stored_value_its_code_its_name_and_whether_it_is_retired()
    {
        var leaded = CodedFuel.Leaded;

        var said = (leaded.Value, leaded.Code, leaded.Name, leaded.IsRetired, leaded.IsKnown, leaded.ToString());

        Assert.Equal((3, "L", "Ólmozott benzin", true, true, "L"), said);
    }

    [Fact]
    public void Create_finds_the_declared_value_its_stored_value_names_retired_ones_too()
    {
        var diesel = CodedFuel.Create(1);

        var leaded = CodedFuel.Create(3);

        Assert.Same(CodedFuel.Diesel, diesel);
        Assert.Same(CodedFuel.Leaded, leaded);
        Assert.Same(CodedCorrection.SelfCheck, CodedCorrection.Create("O"));
    }

    [Fact]
    public void Create_refuses_a_value_the_code_does_not_declare_under_the_field_it_came_from()
    {
        var refused = Assert.ThrowsAny<UnprocessableContent>(() => CodedCorrection.Create("X", "Kind"));

        var failure = Assert.Single(refused.Failures);

        Assert.Equal(["Kind"], failure.Fields);
        Assert.Contains("\"X\"", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TryCreate_and_Check_say_the_same_without_an_exception()
    {
        var found = CodedFuel.TryCreate(2, out var adBlue, out var none);

        var missing = CodedFuel.TryCreate(9, out var nothing, out var problems);

        Assert.True(found);
        Assert.Same(CodedFuel.AdBlue, adBlue);
        Assert.Empty(none);
        Assert.False(missing);
        Assert.Null(nothing);
        Assert.Single(problems);
        Assert.Empty(CodedFuel.Check(1));
        Assert.Single(CodedFuel.Check(9));
    }

    [Fact]
    public void Inside_a_load_a_value_the_code_does_not_declare_is_read_as_unknown()
    {
        CodedFuel unknown;
        using (GeneratedValueRules.Loading())
        {
            unknown = CodedFuel.Create(99);
        }

        var said = (unknown.Value, unknown.Code, unknown.Name, unknown.IsKnown, unknown.IsRetired);

        Assert.Equal((99, "99", "99", false, false), said);
        Assert.DoesNotContain(unknown, CodedFuel.Every);
    }

    [Fact]
    public void Two_values_are_equal_when_they_store_the_same_value()
    {
        CodedCorrection first;
        CodedCorrection second;
        using (GeneratedValueRules.Loading())
        {
            (first, second) = (CodedCorrection.Create("Z"), CodedCorrection.Create("Z"));
        }

        var same = first == second;

        Assert.True(same);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(CodedCorrection.Plain, first);
    }

    [Fact]
    public void Json_writes_a_value_as_its_stored_value_and_reads_it_back_as_the_declared_one()
    {
        var payment = new CodedPayment(CodedFuel.AdBlue, CodedCorrection.Correction);

        var json = JsonSerializer.Serialize(payment, Web);
        var read = JsonSerializer.Deserialize<CodedPayment>(json, Web)!;

        Assert.Equal("""{"fuelType":2,"correction":"H"}""", json);
        Assert.Same(CodedFuel.AdBlue, read.FuelType);
        Assert.Same(CodedCorrection.Correction, read.Correction);
    }

    [Fact]
    public void Json_reads_a_value_the_code_no_longer_declares_as_unknown()
    {
        const string json = """{"fuelType":7,"correction":null}""";

        var read = JsonSerializer.Deserialize<CodedPayment>(json, Web)!;

        Assert.False(read.FuelType.IsKnown);
        Assert.Equal(7, read.FuelType.Value);
        Assert.Null(read.Correction);
    }
}
