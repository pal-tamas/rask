using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK130's and RASK369's quick-fix: a bare property becomes a value object declared from the attributes written on
///     it.
/// </summary>
public class ValueObjectFromRulesCodeFixTests
{
    private static string Supplier(string member) => $$"""
        using System;
        using System.ComponentModel.DataAnnotations;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;
        public sealed partial class Supplier : Aggregate<Guid>
        {
            private Supplier() { }
            {{member}}
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new PrimitiveStatePropertyAnalyzer(), new ValueObjectFromRulesCodeFixProvider(), "RASK130", source,
            "Rask.Data", "Rask.Cqrs");

    private static Task<bool> Offered(string source) =>
        CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new PrimitiveStatePropertyAnalyzer(), new ValueObjectFromRulesCodeFixProvider(), "RASK130", source,
            "Rask.Data", "Rask.Cqrs");

    [Theory]
    [InlineData("[StringLength(200)] public string Name { get; private set; } = \"\";", "Text(Value, MaxLength: 200, Required: false)")]
    [InlineData("[Required, StringLength(200, MinimumLength = 2)] public string Name { get; private set; } = \"\";", "Text(Value, MaxLength: 200, MinLength: 2)")]
    [InlineData("[MaxLength(50)] [MinLength(1)] public string Name { get; private set; } = \"\";", "Text(Value, MaxLength: 50, MinLength: 1)")]
    public async Task A_length_attribute_becomes_the_Text_base_argument_that_says_it(string member, string declared)
    {
        var source = Supplier(member);

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed partial record SupplierName(string Value) : " + declared + ";", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Length(", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("[Required", fixed_, StringComparison.Ordinal);
        Assert.Contains("public SupplierName Name { get; private set; } = null!;", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Range(0, 1000)] public decimal Litres { get; private set; }", "SupplierLitres(decimal Value) : Number(Value, Min: 0, Max: 1000)")]
    [InlineData("[Range(1, 10)] public int Rank { get; private set; }", "SupplierRank(int Value) : Integer(Value, Min: 1, Max: 10)")]
    [InlineData("public DateOnly Since { get; private set; }", "SupplierSince(DateOnly Value) : Day(Value)")]
    public async Task A_number_or_a_day_becomes_the_base_record_that_holds_it(string member, string declared)
    {
        var source = Supplier(member);

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed partial record " + declared + ";", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("[Range", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_optional_property_becomes_an_optional_value_object()
    {
        var source = Supplier("[MaxLength(254)] public string? Email { get; private set; }");

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed partial record SupplierEmail(string Value) : Text(Value, MaxLength: 254);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public SupplierEmail? Email { get; private set; }", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Required_optional_property_becomes_a_required_value_object_and_the_attribute_goes()
    {
        var source = Supplier("[Required, MaxLength(254)] public string? Email { get; private set; }");

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed partial record SupplierEmail(string Value) : Text(Value, MaxLength: 254);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public SupplierEmail Email { get; private set; } = null!;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Required", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_without_the_values_namespace_gets_its_using()
    {
        const string source = """
            using System;
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            namespace Shop;
            public sealed partial class Supplier : Aggregate<Guid>
            {
                private Supplier() { }
                [MaxLength(200)] public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains("using Rask.Values;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed partial record SupplierName(string Value) : Text(Value, MaxLength: 200, Required: false);", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[StringLength(200, ErrorMessage = \"Too long\")] public string Name { get; private set; } = \"\";")]
    [InlineData("[EmailAddress] public string Name { get; private set; } = \"\";")]
    [InlineData("[Required(ErrorMessage = \"Say it\")] public string Name { get; private set; } = \"\";")]
    [InlineData("[MaxLength(100)] [StringLength(200)] public string Name { get; private set; } = \"\";")]
    [InlineData("public Guid Reference { get; private set; }")]
    [InlineData("public string Name { get; private set; } = \"\"; public sealed partial record SupplierName(string Value) : Text(Value);")]
    public async Task No_fix_is_offered_where_the_value_object_would_not_say_what_was_written(string member)
    {
        var source = Supplier(member);

        var offered = await Offered(source);

        Assert.False(offered);
    }
}
