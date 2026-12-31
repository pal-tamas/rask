using Microsoft.CodeAnalysis;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>RASK391 and RASK392: a control of the app's own written with no <c>Bind</c>, in a field of another type and in no field.</summary>
public sealed class UnboundControlAnalyzerTests
{
    [Theory]
    [InlineData("Field(() => Fee.Price)[SumField]")]
    [InlineData("Field(() => Fee.Weight)[SumField.Unit(\"EUR\")]")]
    [InlineData("Field(() => Fee.Price)[\"beside\", Foreign ? SumField.Unit(\"EUR\") : SumField]")]
    [InlineData("Field(() => Fee.Note)[AnyField]")]
    [InlineData("Field(() => Fee.Note)[SumField.Bind(() => Fee.Price)]")]
    [InlineData("Div[SumField.Bind(() => Fee.Price), SumField.Value(3), AnyField.Bind(() => Fee.Note)]")]
    [InlineData("Div[SumField.Unit(\"EUR\").Bind(() => Fee.Price)]")]
    public async Task A_control_with_a_member_of_its_type_is_left_alone(string rendered)
    {
        var diagnostics = await Analyzed(rendered);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Field(() => Fee.Note)[SumField]", "SumField is a control for decimal?, and this field's member is string")]
    [InlineData("Field(() => Fee.Count)[SumField.Unit(\"EUR\")]", "SumField is a control for decimal?, and this field's member is int")]
    [InlineData("Field(() => Fee.Note)[Foreign ? SumField : SumField.Bind(() => Fee.Price)]", "SumField is a control for decimal?, and this field's member is string")]
    public async Task A_control_of_another_type_is_an_error_that_names_both(string rendered, string said)
    {
        var diagnostics = await Analyzed(rendered);

        var only = Assert.Single(diagnostics);
        Assert.Equal(("RASK391", DiagnosticSeverity.Error), (only.Id, only.Severity));
        Assert.Equal(said, only.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("SumField")]
    [InlineData("Div[SumField]")]
    [InlineData("Div[AnyField.Hint(\"h\")]")]
    [InlineData("Field(() => Fee.Price)[SumField.Bind(() => Fee.Price), Div[SumField]]")]
    public async Task A_control_nothing_gives_a_member_is_an_error(string rendered)
    {
        var diagnostics = await Analyzed(rendered);

        var only = Assert.Single(diagnostics);
        Assert.Equal(("RASK392", DiagnosticSeverity.Error), (only.Id, only.Severity));
        Assert.Contains(".Bind(…) or .Value(…)", only.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static async Task<IReadOnlyList<Diagnostic>> Analyzed(string rendered) =>
        await CompiledAnalysis.RunAsync(BuilderGeneratorHarness.Compile($$"""
            using System;
            using System.Linq.Expressions;
            using Rask;
            using Rask.Core;
            using Rask.Core.Forms;
            namespace Rask
            {
                /// <summary>The kit's field, as its assembly names it.</summary>
                public sealed partial class UiBoundField<T> : Component
                {
                    public required Expression<Func<T>> Bind { get; set; }
                    protected override Component? Render() => null;
                }
            }

            namespace Harbour
            {
                public sealed class Fee
                {
                    public decimal? Price { get; set; }
                    public decimal Weight { get; set; }
                    public int Count { get; set; }
                    public string? Note { get; set; }
                }

                public sealed partial class SumField : Component, IFormControl<decimal?>
                {
                    public Expression<Func<decimal?>>? Bind { get; set; }
                    public Validator<decimal?>? Validate { get; set; }
                    public Callback<decimal?> AfterBind { get; set; }
                    public decimal? Value { get; set; }
                    public Callback<decimal?> OnChange { get; set; }
                    public string? Unit { get; set; }
                    protected override Component? Render() => null;
                }

                public sealed partial class AnyField<T> : Component, IFormControl<T>
                {
                    public Expression<Func<T>>? Bind { get; set; }
                    public Validator<T>? Validate { get; set; }
                    public Callback<T> AfterBind { get; set; }
                    public T? Value { get; set; }
                    public Callback<T> OnChange { get; set; }
                    public string? Hint { get; set; }
                    protected override Component? Render() => null;
                }

                public sealed partial class FeePage : Component
                {
                    private static Fee Fee { get; } = new();
                    private bool Foreign { get; set; }
                    private static UiBoundField<T> Field<T>(Expression<Func<T>> bind) => UiBoundField.Bind(bind);

                    protected override Component? Render() => {{rendered}};
                }
            }
            """), new UnboundControlAnalyzer());
}
