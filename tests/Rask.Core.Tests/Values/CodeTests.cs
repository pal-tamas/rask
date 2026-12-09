using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A currency the app keeps in code: an id with a code of its own, one of them no longer used.</summary>
public sealed partial record CodedCurrency : Code
{
    [Display(Name = "Forint")]
    public static readonly CodedCurrency Huf = new(1, "HUF");

    [Display(Name = "Euró")]
    public static readonly CodedCurrency Eur = new(2, "EUR");

    [Retired]
    [Display(Name = "Fehérorosz rubel")]
    public static readonly CodedCurrency Byr = new(3, "BYR");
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

public sealed record CodedPayment(CodedCurrency Currency, CodedCorrection? Correction);

// A fixed set of values declared in code: its statics are the values, listed, named and read with no reflection; a
// stored value it no longer declares is read as unknown and never breaks a read.
public sealed class CodeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void All_lists_the_values_not_retired_and_Every_lists_them_all_in_their_order()
    {
        var all = CodedCurrency.All;

        var every = CodedCurrency.Every;

        Assert.Equal([CodedCurrency.Huf, CodedCurrency.Eur], all);
        Assert.Equal([CodedCurrency.Huf, CodedCurrency.Eur, CodedCurrency.Byr], every);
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
        var byr = CodedCurrency.Byr;

        var said = (byr.Value, byr.Code, byr.Name, byr.IsRetired, byr.IsKnown, byr.ToString());

        Assert.Equal((3, "BYR", "Fehérorosz rubel", true, true, "BYR"), said);
    }

    [Fact]
    public void Create_finds_the_declared_value_its_stored_value_names_retired_ones_too()
    {
        var huf = CodedCurrency.Create(1);

        var byr = CodedCurrency.Create(3);

        Assert.Same(CodedCurrency.Huf, huf);
        Assert.Same(CodedCurrency.Byr, byr);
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
        var found = CodedCurrency.TryCreate(2, out var eur, out var none);

        var missing = CodedCurrency.TryCreate(9, out var nothing, out var problems);

        Assert.True(found);
        Assert.Same(CodedCurrency.Eur, eur);
        Assert.Empty(none);
        Assert.False(missing);
        Assert.Null(nothing);
        Assert.Single(problems);
        Assert.Empty(CodedCurrency.Check(1));
        Assert.Single(CodedCurrency.Check(9));
    }

    [Fact]
    public void Inside_a_load_a_value_the_code_does_not_declare_is_read_as_unknown()
    {
        CodedCurrency unknown;
        using (GeneratedValueRules.Loading())
        {
            unknown = CodedCurrency.Create(99);
        }

        var said = (unknown.Value, unknown.Code, unknown.Name, unknown.IsKnown, unknown.IsRetired);

        Assert.Equal((99, "99", "99", false, false), said);
        Assert.DoesNotContain(unknown, CodedCurrency.Every);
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
        var payment = new CodedPayment(CodedCurrency.Eur, CodedCorrection.Correction);

        var json = JsonSerializer.Serialize(payment, Web);
        var read = JsonSerializer.Deserialize<CodedPayment>(json, Web)!;

        Assert.Equal("""{"currency":2,"correction":"H"}""", json);
        Assert.Same(CodedCurrency.Eur, read.Currency);
        Assert.Same(CodedCorrection.Correction, read.Correction);
    }

    [Fact]
    public void Json_reads_a_value_the_code_no_longer_declares_as_unknown()
    {
        const string json = """{"currency":7,"correction":null}""";

        var read = JsonSerializer.Deserialize<CodedPayment>(json, Web)!;

        Assert.False(read.Currency.IsKnown);
        Assert.Equal(7, read.Currency.Value);
        Assert.Null(read.Correction);
    }
}
