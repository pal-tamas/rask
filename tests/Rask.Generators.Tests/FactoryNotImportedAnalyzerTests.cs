using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK043 / RASK118. Inside a component the entries are inherited members; anywhere else they come from the
///     project's generated <c>Markup</c> class, behind <c>using static</c> below the namespace line or as
///     <c>Markup.X</c>. Without it the simple name binds to the component TYPE and the compiler says CS0119 /
///     CS0021 / CS0120, which names neither Rask nor the import. These pin that the analyzer names it, and that
///     it stays quiet wherever the name really does resolve.
/// </summary>
public class FactoryNotImportedAnalyzerTests
{
    // A component library plus one caller. `Generated.Card` is the factory the caller is missing; it is
    // hand-written here rather than generated, since this test drives the ANALYZER, not the emission.
    private const string Library = """
        using Rask.Core;

        namespace Demo.Ui
        {
            public sealed class Card : Component { }

            public static class Generated
            {
                public static Card Card() => new();
            }
        }
        """;

    [Fact]
    public async Task A_component_named_in_a_non_component_without_the_import_reports_RASK043()
    {
        var d = Assert.Single(await Diagnostics("""
            using Demo.Ui;

            namespace Demo
            {
                public static class Parts
                {
                    public static object Build() => Card();
                }
            }
            """));

        Assert.Equal("RASK043", d.Id);
        Assert.Contains("'Card'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Demo.Parts", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'using static Rask.Markup;' below the file's 'namespace' line", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("CS0119", d.GetMessage(), StringComparison.Ordinal);
    }

    // The children indexer is the other half of a factory call, and a no-argument entry reaches the tree
    // through it alone — so it has to report as well.
    [Fact]
    public async Task The_children_indexer_on_a_component_type_reports_RASK043() =>
        Assert.Equal("RASK043", Assert.Single(await Diagnostics("""
            using Demo.Ui;

            namespace Demo
            {
                public static class Parts
                {
                    public static object Build() => Card["hi"];
                }
            }
            """)).Id);

    // The fix: the project's Markup class, imported below the namespace line, where it wins over the type a using at
    // the top of the file brought in. Hand-written here, since this test drives the ANALYZER, not the emission.
    [Fact]
    public async Task Importing_the_markup_class_below_the_namespace_line_silences_it() =>
        Assert.Empty(await Diagnostics("""
            using Demo.Ui;

            namespace Demo
            {
                public static class Markup
                {
                    public static Card Card => new();
                }
            }

            namespace Demo.Pages
            {
                using static Demo.Markup;

                public static class Parts
                {
                    public static object Build() => Card;
                }
            }
            """));

    // Inside a component the entry is a member of the enclosing type and wins the lookup outright, so
    // this situation cannot arise there — and if it did, the answer would be the chain, not an import.
    [Fact]
    public async Task Inside_a_component_it_stays_quiet() =>
        Assert.Empty(await Diagnostics("""
            using Rask.Core;
            using Demo.Ui;

            namespace Demo
            {
                public sealed class Page : Component
                {
                    public static Card Card => null!;

                    protected override Component? Render() => Card;
                }
            }
            """));

    [Fact]
    public async Task A_type_that_is_not_a_component_is_not_its_business() =>
        Assert.Empty(await Diagnostics("""
            namespace Demo
            {
                public sealed class Ticket { }

                public static class Parts
                {
                    public static object? Build() => null;
                }
            }
            """));

    // A qualified call already says where it comes from — including the escape hatch the migration uses.
    [Fact]
    public async Task A_qualified_factory_call_is_not_reported() =>
        Assert.Empty(await Diagnostics("""
            namespace Demo
            {
                public static class Parts
                {
                    public static object Build() => Demo.Tw.Generated.Card();
                }
            }
            """));

    // The real thing, not a stand-in: this is the exact shape the discovery migration produced ~1,700
    // times. Outside a host `Div` used to lose to the type Div (CS0119); the type is HTMLDivElement now, so the
    // name resolves to nothing (CS0103), and RASK043 still says why.
    [Fact]
    public async Task The_real_Rask_Core_tags_are_reported_and_the_real_import_silences_it()
    {
        const string body = """
            namespace Demo
            {
                internal static class Parts
                {
                    public static object Loading() => Div(Class: "spinner");
                }
            }
            """;

        var d = Assert.Single(await Diagnostics("using Rask.Core.Components;\n" + body));
        Assert.Equal("RASK043", d.Id);
        Assert.Contains("using static Rask.Markup;", d.GetMessage(), StringComparison.Ordinal);

        // …and the import it names actually silences it.
        Assert.Empty(await Diagnostics(
            "using Rask.Core.Components;\n"
            + body.Replace("namespace Demo\n{\n", "namespace Demo\n{\n    using static Rask.Markup;\n\n")));
    }

    // #1306: a mail body built in a job. The receipt is a real component with a step, and the builder
    // surface is generated, so the compiler's own CS0120 is the one the developer would have seen alone.
    private const string Receipt = """
        using Rask.Core;

        namespace Shop
        {
            public sealed class OrderReceipt : Component
            {
                public int? OrderId { get; set; }

                public static string Subject => "Your order";

                protected override Component? Render() => null;
            }
        }
        """;

    [Fact]
    public async Task A_chain_step_on_a_component_type_in_a_plain_class_reports_RASK118()
    {
        const string mailer = """
            namespace Shop
            {
                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        var d = Assert.Single(analyzer);
        Assert.Equal("RASK118", d.Id);
        Assert.Contains("'OrderReceipt.OrderId'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'Shop.ReceiptMailer'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'Markup.OrderReceipt.OrderId(…)'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'using static Shop.Markup;'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(compiler, c => c.Id == "CS0120");
    }

    [Fact]
    public async Task Starting_the_chain_from_markup_silences_RASK118_and_the_chain_compiles()
    {
        const string mailer = """
            namespace Shop
            {
                public sealed class ReceiptMailer
                {
                    public object Body() => Markup.OrderReceipt.OrderId(42);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        Assert.Empty(analyzer);
        Assert.Empty(compiler);
    }

    [Fact]
    public async Task The_import_below_the_namespace_line_of_another_namespace_makes_the_bare_chain_compile()
    {
        const string mailer = """
            namespace Shop.Mail
            {
                using static Shop.Markup;

                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        Assert.Empty(analyzer);
        Assert.Empty(compiler);
    }

    [Fact]
    public async Task The_same_import_above_the_namespace_line_loses_to_the_component_type()
    {
        const string mailer = """
            using static Shop.Markup;

            namespace Shop.Mail
            {
                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        Assert.Equal("RASK118", Assert.Single(analyzer).Id);
        Assert.Contains(compiler, c => c.Id == "CS0120");
    }

    [Fact]
    public async Task A_static_member_or_a_nameof_through_the_component_type_is_not_reported()
    {
        const string mailer = """
            namespace Shop
            {
                public sealed class ReceiptMailer
                {
                    public string Subject() => OrderReceipt.Subject + nameof(OrderReceipt.OrderId);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        Assert.Empty(analyzer);
        Assert.Empty(compiler);
    }

    [Fact]
    public async Task An_element_chain_in_a_plain_class_reports_RASK043_on_the_element()
    {
        const string parts = """
            namespace Shop
            {
                public static class Parts
                {
                    public static object Loading() => Div.Class("spinner");
                }
            }
            """;

        var (analyzer, _) = await SurfaceDiagnostics(parts);

        var d = Assert.Single(analyzer);
        Assert.Equal("RASK043", d.Id);
        Assert.Contains("'Div'", d.GetMessage(), StringComparison.Ordinal);
    }

    private static async Task<(ImmutableArray<Diagnostic> Analyzer, ImmutableArray<Diagnostic> Compiler)>
        SurfaceDiagnostics(string source)
    {
        // Named after the root namespace the sources declare, so the generator writes `Shop.Markup` for them.
        var compilation = GeneratorDriverFixture.WithBuilderSurface(CSharpCompilation.Create(
            "Shop",
            new[]
            {
                CSharpSyntaxTree.ParseText(Receipt, new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)),
            },
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable)));

        var analyzer = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FactoryNotImportedAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        var compiler = compilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return (analyzer, compiler);
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(Library, new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)),
            },
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FactoryNotImportedAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }
}
