using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK369 and RASK370: DataAnnotations validation Rask no longer asks.</summary>
public class ValidationAttributeAnalyzerTests
{
    // ---- RASK369 ----

    [Fact]
    public async Task Every_validation_attribute_on_a_member_a_parameter_or_a_type_is_a_RASK369_error()
    {
        const string source = """
            using System;
            using System.ComponentModel.DataAnnotations;
            namespace Shop;
            [CustomValidation(typeof(Order), nameof(Order.Check))]
            public sealed class Order
            {
                [Required, StringLength(80)] public string? Name { get; set; }
                [Range(1, 10)] public int Count { get; set; }
                [DataType(DataType.MultilineText)] public string Note { get; set; } = "";
                [EmailAddress] public string Mail = "";
                public static ValidationResult? Check(Order order) => ValidationResult.Success;
            }
            public sealed record PlaceOrder([Required] string Reference);
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValidationAttributeAnalyzer(), source);

        var flagged = diagnostics.Select(d => d.Flagged()).ToList();
        Assert.Equal(
            ["CustomValidation(typeof(Order), nameof(Order.Check))", "Required", "StringLength(80)", "Range(1, 10)",
             "DataType(DataType.MultilineText)", "EmailAddress", "Required"],
            flagged);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.All(diagnostics, d => Assert.Equal("RASK369", d.Id));
    }

    [Theory]
    [InlineData("[Required] public string? Name { get; set; }", "[Required] on 'Order.Name' is no longer asked by Rask — hold the value without '?'")]
    [InlineData("[StringLength(80)] public string Name { get; set; } = \"\";", "Text(Value, MaxLength: …")]
    [InlineData("[Range(1, 10)] public int Count { get; set; }", "Number(Value, Min: …, Max: …)")]
    [InlineData("[DataType(DataType.Date)] public DateTime Day { get; set; }", "hold a DateOnly, or a Day value object")]
    [InlineData("[DataType(DataType.Password)] public string Secret { get; set; } = \"\";", "hold a Password value object")]
    [InlineData("[Compare(nameof(Name))] public string Again { get; set; } = \"\"; public string Name { get; set; } = \"\";", "write the rule in the type's Rules() (IRules, Rask.Values)")]
    public async Task The_message_says_what_to_write_instead(string member, string said)
    {
        var source = """
            using System;
            using System.ComponentModel.DataAnnotations;
            namespace Shop;
            public sealed class Order
            {
            """ + member + "\n}";

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValidationAttributeAnalyzer(), source);

        Assert.Contains(said, Assert.Single(diagnostics).GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_display_attribute_and_MSBuilds_Required_are_not_validation()
    {
        const string source = """
            using System.ComponentModel;
            using System.ComponentModel.DataAnnotations;
            namespace Microsoft.Build.Framework { public sealed class RequiredAttribute : System.Attribute { } }
            namespace Shop
            {
                public sealed class Order
                {
                    [Display(Name = "Név"), DisplayFormat(NullDisplayText = "–"), Editable(false), UIHint("Switch"), ScaffoldColumn(false)]
                    public string Name { get; set; } = "";
                    [Microsoft.Build.Framework.Required] public string Task { get; set; } = "";
                    [Key] public int Id { get; set; }
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValidationAttributeAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    // ---- RASK370 ----

    [Fact]
    public async Task A_model_that_validates_itself_is_a_RASK370_error_pointing_at_Rules()
    {
        const string source = """
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            namespace Shop;
            public sealed class Shipment : IValidatableObject
            {
                public IEnumerable<ValidationResult> Validate(ValidationContext context) => [];
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValidatableObjectAnalyzer(), source);

        var found = Assert.Single(diagnostics);
        Assert.Equal("RASK370", found.Id);
        Assert.Equal(DiagnosticSeverity.Error, found.Severity);
        Assert.Equal("IValidatableObject", found.Flagged());
        Assert.Contains("write its rules in Rules() (IRules, Rask.Values)", found.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_aggregate_that_validates_itself_is_told_to_write_Saving()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, IValidatableObject
            {
                public IEnumerable<ValidationResult> Validate(ValidationContext context) => [];
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValidatableObjectAnalyzer(), source);

        var found = Assert.Single(diagnostics);
        Assert.Contains("an override of Saving()", found.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("true", found.Properties[ValidatableObjectAnalyzer.EntityKey]);
    }

    [Fact]
    public async Task A_type_that_inherits_the_interface_from_its_base_is_reported_once_on_the_base()
    {
        const string source = """
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;
            namespace Shop;
            public abstract class Checked : IValidatableObject
            {
                public IEnumerable<ValidationResult> Validate(ValidationContext context) => [];
            }
            public sealed class Shipment : Checked { }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValidatableObjectAnalyzer(), source);

        Assert.Contains("'Checked'", Assert.Single(diagnostics).GetMessage(), StringComparison.Ordinal);
    }
}
