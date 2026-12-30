using Microsoft.CodeAnalysis;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>RASK388: an id bound with nothing that says which rows it is picked from.</summary>
public sealed class IdWithoutChoicesAnalyzerTests
{
    [Theory]
    [InlineData("Ui.Field.Bind(() => r.Company)", "Company")]
    [InlineData("Ui.Field.Bind(() => r.Before)", "Before")]
    [InlineData("Ui.Field.Bind(() => r.Token)", "Token")]
    [InlineData("Ui.Field.Bind(() => r.Company).Class(\"wide\")", "Company")]
    [InlineData("Ui.Field.Bind(() => r.Company)[Ui.FieldLabel[\"Company\"], Ui.FieldDescription.Class(\"x\")[\"Whose it is.\"]]", "Company")]
    [InlineData("Ui.Combobox.Bind(() => r.Company)", "Company")]
    [InlineData("Ui.Select.Bind(() => r.Before).Class(\"wide\")", "Before")]
    public async Task An_id_with_no_rows_is_an_error_at_its_Bind(string rendered, string member)
    {
        var diagnostics = await Analyzed(rendered);

        var only = Assert.Single(diagnostics);
        Assert.Equal(("RASK388", DiagnosticSeverity.Error), (only.Id, only.Severity));
        Assert.StartsWith(member + " is an id, picked from rows: write ", only.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ui.Field.Bind(() => r.Company)[Ui.Combobox.Items(\"rows\")]")]
    [InlineData("Ui.Field.Bind(() => r.Company)[Ui.FieldLabel[\"Whose\"], Picker(r)]")]
    [InlineData("Ui.Combobox.Bind(() => r.Company).Class(\"wide\").Items(\"rows\")")]
    [InlineData("Ui.Select.Bind(() => r.Company)[Ui.Combobox]")]
    [InlineData("Ui.Field.Bind(() => r.Name)")]
    [InlineData("Ui.Field.Bind(() => r.Weight)")]
    [InlineData("Ui.Field[Ui.FieldLabel[\"Company\"]]")]
    public async Task Rows_and_a_member_that_is_no_id_are_left_alone(string rendered)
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
                    public static ListSeed Combobox => new();
                    public static SelectSeed Select => new();
                    public static Part FieldLabel => new();
                    public static Part FieldDescription => new();
                }

                public class Part { public Part Class(string name) => this; public Part Items(object rows) => this; public Part this[params object?[] children] => this; }
                public sealed class FieldSeed : Part { public UiBoundField<T> Bind<T>(Expression<Func<T>> member) => new(); }
                public sealed class ListSeed : Part { public UiBoundCombobox<T> Bind<T>(Expression<Func<T>> member) => new(); }
                public sealed class SelectSeed : Part { public UiBoundSelect<T> Bind<T>(Expression<Func<T>> member) => new(); }
                public sealed class UiBoundField<T> : Part { }
                public sealed class UiBoundCombobox<T> : Part { public new UiBoundCombobox<T> Class(string name) => this; }
                public sealed class UiBoundSelect<T> : Part { }
            }

            namespace Harbour
            {
                public readonly record struct CompanyId(int Value);

                public sealed class Berth
                {
                    public CompanyId Company { get; set; }
                    public CompanyId? Before { get; set; }
                    public Guid Token { get; set; }
                    public string Name { get; set; } = "";
                    public decimal Weight { get; set; }
                }

                public static class Page
                {
                    public static Part Render(Berth r) => {{rendered}};

                    private static Part Picker(Berth r) => new();
                }
            }
            """), new IdWithoutChoicesAnalyzer());
}
