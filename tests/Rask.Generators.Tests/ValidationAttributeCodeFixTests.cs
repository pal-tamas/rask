using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK369's and RASK370's quick-fixes: validation Rask no longer asks moves to the value object and Rules().</summary>
public class ValidationAttributeCodeFixTests
{
    private static string Model(string members) => $$"""
        using System;
        using System.ComponentModel.DataAnnotations;
        using Rask.Values;
        namespace Shop;
        public readonly partial record struct CompanyId(int Value);
        public sealed class Order
        {
            {{members}}
        }
        """;

    [Fact]
    public async Task A_length_and_a_Required_become_one_value_object_from_the_first_attributes_fix()
    {
        var source = Model("[Required, StringLength(80)] public string? Name { get; set; }");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ValidationAttributeAnalyzer(), new ValueObjectFromRulesCodeFixProvider(), "RASK369", source, "Rask.Data");

        Assert.Contains("public sealed partial record OrderName(string Value) : Text(Value, MaxLength: 80);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public OrderName Name { get; set; } = null!;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("StringLength", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_declares_one_value_object_per_property_whatever_its_attribute_count()
    {
        const string source = """
            using System.ComponentModel.DataAnnotations;
            using Rask.Values;
            namespace Shop;
            public sealed class Order
            {
                [Required, StringLength(80)] public string? Name { get; set; }
            }
            public sealed class Line
            {
                [Range(1, 10)] public int Count { get; set; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new ValidationAttributeAnalyzer(), new ValueObjectFromRulesCodeFixProvider(), "RASK369", source, "Rask.Data");

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(fixed_, "record OrderName"));
        Assert.Contains("public sealed partial record OrderName(string Value) : Text(Value, MaxLength: 80);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed partial record LineCount(int Value) : Integer(Value, Min: 1, Max: 10);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("[Range", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("StringLength", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Required] public CompanyId? Company { get; set; }", "public CompanyId Company { get; set; }")]
    [InlineData("[Required] public DateOnly? Due { get; set; }", "public DateOnly Due { get; set; }")]
    [InlineData("[Required] public Uri? Link { get; set; }", "public Uri? Link { get; set; }")]
    [InlineData("[DataType(DataType.Date)] public DateTime Day { get; set; }", "public DateTime Day { get; set; }")]
    [InlineData("[Display(Name = \"Cég\"), Required] public CompanyId? Company { get; set; }", "[Display(Name = \"Cég\")] public CompanyId Company { get; set; }")]
    public async Task A_Required_or_a_DataType_comes_off_and_a_Required_value_its_question_mark(string member, string after)
    {
        var source = Model(member);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ValidationAttributeAnalyzer(), new ValidationAttributeCodeFixProvider(), "RASK369", source, "Rask.Data");

        Assert.Contains(after, fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Required", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("[DataType", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_removal_is_offered_for_a_rule_that_would_be_lost()
    {
        var source = Model("[EmailAddress] public string Mail { get; set; } = \"\";");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new ValidationAttributeAnalyzer(), new ValidationAttributeCodeFixProvider(), "RASK369", source, "Rask.Data");

        Assert.False(offered);
    }

    [Fact]
    public async Task A_validatable_model_becomes_IRules_and_its_results_problems()
    {
        const string source = """
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            namespace Shop;
            public sealed class Shipment : IValidatableObject
            {
                public int Pickup { get; set; }
                public int Delivery { get; set; }

                public IEnumerable<ValidationResult> Validate(ValidationContext context)
                {
                    if (Delivery <= Pickup)
                    {
                        yield return new ValidationResult("Delivery is after pickup.", [nameof(Delivery)]);
                    }

                    if (Pickup < 0)
                    {
                        yield return new ValidationResult("Not before the start.", new[] { "Pickup" });
                    }

                    yield return new ValidationResult("Something else.");
                }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ValidatableObjectAnalyzer(), new ValidatableObjectCodeFixProvider(), "RASK370", source, "Rask.Data");

        Assert.Contains("public sealed class Shipment : IRules", fixed_, StringComparison.Ordinal);
        Assert.Contains("public async IAsyncEnumerable<Problem> Rules()", fixed_, StringComparison.Ordinal);
        Assert.Contains("yield return Problem.At(Delivery, \"Delivery is after pickup.\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("yield return Problem.At(Pickup, \"Not before the start.\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("yield return Problem.Whole(\"Something else.\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("using Rask.Values;", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_validatable_aggregate_drops_the_interface_and_overrides_Saving()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, IValidatableObject
            {
                public int Count { get; private set; }

                public IEnumerable<ValidationResult> Validate(ValidationContext context)
                {
                    if (Count < 0) yield return new ValidationResult("Never below none.", [nameof(Count)]);
                }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ValidatableObjectAnalyzer(), new ValidatableObjectCodeFixProvider(), "RASK370", source, "Rask.Data");

        Assert.Contains("public sealed class Order : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IValidatableObject", fixed_, StringComparison.Ordinal);
        Assert.Contains("protected override async IAsyncEnumerable<Problem> Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("yield return Problem.At(Count, \"Never below none.\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_fix_is_offered_for_a_Validate_that_reads_its_context()
    {
        const string source = """
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            namespace Shop;
            public sealed class Shipment : IValidatableObject
            {
                public IEnumerable<ValidationResult> Validate(ValidationContext context)
                {
                    if (context.Items.Count > 0) yield return new ValidationResult("Odd.");
                }
            }
            """;

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new ValidatableObjectAnalyzer(), new ValidatableObjectCodeFixProvider(), "RASK370", source, "Rask.Data");

        Assert.False(offered);
    }
}
