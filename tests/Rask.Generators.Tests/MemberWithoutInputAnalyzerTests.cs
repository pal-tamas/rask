using Microsoft.CodeAnalysis;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>RASK390: money or a range of days bound where one input would have to hold it.</summary>
public sealed class MemberWithoutInputAnalyzerTests
{
    [Theory]
    [InlineData("Ui.Field.Bind(() => r.Price)", "Price is an amount and a currency")]
    [InlineData("Ui.Input.Bind(() => r.Stay)", "Stay is two days")]
    [InlineData("Ui.Input.Bind(() => r.Price)", "Price is an amount and a currency")]
    public async Task One_input_for_two_parts_is_an_error_that_says_what_to_write(string rendered, string said)
    {
        var diagnostics = await Analyzed(rendered);

        var only = Assert.Single(diagnostics);
        Assert.Equal(("RASK390", DiagnosticSeverity.Error), (only.Id, only.Severity));
        var message = only.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith(said + ", which no one input holds: write ", message, StringComparison.Ordinal);
        Assert.Contains(said.Contains("days", StringComparison.Ordinal) ? "[Ui.Calendar.NumberOfMonths(2)]" : "[MoneyField.Bind(() => r.Price)]", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ui.Field.Bind(() => r.Price)[MoneyField.Bind(() => r.Price)]")]
    [InlineData("Ui.Field.Bind(() => r.Stay)[Ui.FieldLabel[\"When\"], Ui.Calendar]")]
    [InlineData("Ui.Field.Bind(() => r.Stay).Class(\"wide\")")]
    [InlineData("Ui.Field.Bind(() => r.Season)")]
    [InlineData("Ui.Field.Bind(() => r.Name)")]
    [InlineData("Ui.Input.Bind(() => r.Name)")]
    public async Task A_control_of_its_own_and_any_other_member_are_left_alone(string rendered)
    {
        var diagnostics = await Analyzed(rendered);

        Assert.Empty(diagnostics);
    }

    // The shape of the kit's own types: this project draws with the kit it replaces.
    private static async Task<IReadOnlyList<Diagnostic>> Analyzed(string rendered) =>
        await CompiledAnalysis.RunAsync(BuilderGeneratorHarness.Compile($$"""
            using System;
            using System.Linq.Expressions;
            using Rask;
            using Rask.Core;

            namespace Rask
            {
                public static class Ui
                {
                    public static FieldSeed Field => new();
                    public static InputSeed Input => new();
                    public static Part FieldLabel => new();
                    public static Part Calendar => new();
                }

                public class Part { public Part Class(string name) => this; public Part this[params object?[] children] => this; }
                public sealed class FieldSeed : Part { public UiBoundField<T> Bind<T>(Expression<Func<T>> member) => new(); }
                public sealed class InputSeed : Part { public UiBoundInput<T> Bind<T>(Expression<Func<T>> member) => new(); }
                public sealed class UiBoundField<T> : Part { }
                public sealed class OwnSeed : Part { public Part Bind<T>(Expression<Func<T>> member) => new(); }
                public abstract class UiBoundTextInput<T> : Part { }
                public sealed class UiBoundInput<T> : UiBoundTextInput<T> { }
            }

            namespace Harbour
            {
                public sealed partial record Season(DateOnly From, DateOnly To) : Rask.Values.DateRange(From, To);

                public sealed class Berth
                {
                    public Rask.Values.Money? Price { get; set; }
                    public Rask.Values.DateRange? Stay { get; set; }
                    public Season? Season { get; set; }
                    public string Name { get; set; } = "";
                }

                public static class Page
                {
                    public static Part Render(Berth r) => {{rendered}};

                    private static OwnSeed MoneyField => new();
                }
            }
            """), new MemberWithoutInputAnalyzer());
}
