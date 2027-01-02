using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A package type the app keeps in code: an id with a code of its own, one of them no longer used.</summary>
public sealed partial record CodedPackage : Code
{
    [Display(Name = "Doboz")]
    public static readonly CodedPackage Box = new(1, "D");

    [Display(Name = "Bag")]
    public static readonly CodedPackage Bag = new(2, "AB");

    [Retired]
    [Display(Name = "Régi láda")]
    public static readonly CodedPackage Crate = new(3, "L");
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

public sealed record CodedPayment(CodedPackage PackageType, CodedCorrection? Correction);

// A fixed set of values declared in code: its statics are the values, listed, named and read with no reflection; a
// stored value it no longer declares is read as unknown and never breaks a read.
public sealed class CodeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void All_lists_the_values_not_retired_and_Every_lists_them_all_in_their_order()
    {
        var all = CodedPackage.All;

        var every = CodedPackage.Every;

        Assert.Equal([CodedPackage.Box, CodedPackage.Bag], all);
        Assert.Equal([CodedPackage.Box, CodedPackage.Bag, CodedPackage.Crate], every);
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
        var leaded = CodedPackage.Crate;

        var said = (leaded.Value, leaded.Code, leaded.Name, leaded.IsRetired, leaded.IsKnown, leaded.ToString());

        Assert.Equal((3, "L", "Régi láda", true, true, "L"), said);
    }

    [Fact]
    public void Create_finds_the_declared_value_its_stored_value_names_retired_ones_too()
    {
        var box = CodedPackage.Create(1);

        var leaded = CodedPackage.Create(3);

        Assert.Same(CodedPackage.Box, box);
        Assert.Same(CodedPackage.Crate, leaded);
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
        var found = CodedPackage.TryCreate(2, out var bag, out var none);

        var missing = CodedPackage.TryCreate(9, out var nothing, out var problems);

        Assert.True(found);
        Assert.Same(CodedPackage.Bag, bag);
        Assert.Empty(none);
        Assert.False(missing);
        Assert.Null(nothing);
        Assert.Single(problems);
        Assert.Empty(CodedPackage.Check(1));
        Assert.Single(CodedPackage.Check(9));
    }

    [Fact]
    public void Inside_a_load_a_value_the_code_does_not_declare_is_read_as_unknown()
    {
        CodedPackage unknown;
        using (GeneratedValueRules.Loading())
        {
            unknown = CodedPackage.Create(99);
        }

        var said = (unknown.Value, unknown.Code, unknown.Name, unknown.IsKnown, unknown.IsRetired);

        Assert.Equal((99, "99", "99", false, false), said);
        Assert.DoesNotContain(unknown, CodedPackage.Every);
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
        var payment = new CodedPayment(CodedPackage.Bag, CodedCorrection.Correction);

        var json = JsonSerializer.Serialize(payment, Web);
        var read = JsonSerializer.Deserialize<CodedPayment>(json, Web)!;

        Assert.Equal("""{"packageType":2,"correction":"H"}""", json);
        Assert.Same(CodedPackage.Bag, read.PackageType);
        Assert.Same(CodedCorrection.Correction, read.Correction);
    }

    [Fact]
    public void Json_reads_a_value_the_code_no_longer_declares_as_unknown()
    {
        const string json = """{"packageType":7,"correction":null}""";

        var read = JsonSerializer.Deserialize<CodedPayment>(json, Web)!;

        Assert.False(read.PackageType.IsKnown);
        Assert.Equal(7, read.PackageType.Value);
        Assert.Null(read.Correction);
    }
}
